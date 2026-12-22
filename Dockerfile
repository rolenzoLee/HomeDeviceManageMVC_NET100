# syntax=docker/dockerfile:1
# 多階段建置，兩個產出目標：
#   docker build --target web      → 網站映像（Cloud Run 服務）
#   docker build --target migrator → 資料庫 migration 映像（Cloud Run Job）

ARG DOTNET_VERSION=10.0

# ---------- 建置 ----------
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /repo
COPY .config/ .config/
COPY src/HomeDeviceManageMVC_NET100/HomeDeviceManageMVC_NET100.csproj src/HomeDeviceManageMVC_NET100/
COPY src/HomeDevice.Core/HomeDevice.Core.csproj src/HomeDevice.Core/
COPY src/HomeDevice.Infrastructure/HomeDevice.Infrastructure.csproj src/HomeDevice.Infrastructure/
RUN dotnet restore src/HomeDeviceManageMVC_NET100/HomeDeviceManageMVC_NET100.csproj && dotnet tool restore
COPY src/ src/
RUN dotnet publish src/HomeDeviceManageMVC_NET100/HomeDeviceManageMVC_NET100.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false
# migration bundle：自包含執行檔，執行時讀環境變數 ConnectionStrings__Default
RUN dotnet ef migrations bundle --configuration Release --self-contained -r linux-x64 --project src/HomeDevice.Infrastructure --startup-project src/HomeDeviceManageMVC_NET100 -o /app/efbundle --force

# ---------- migration 映像 ----------
FROM mcr.microsoft.com/dotnet/runtime-deps:${DOTNET_VERSION} AS migrator
WORKDIR /app
COPY --from=build /app/efbundle /app/efbundle
COPY --from=build /app/publish/appsettings.json /app/appsettings.json
USER $APP_UID
ENTRYPOINT ["/app/efbundle"]

# ---------- 網站映像 ----------
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS web
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "/app/HomeDeviceManageMVC_NET100.dll"]
