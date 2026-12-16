#!/bin/sh
# 容器進入點：先讓 tailscaled 以 userspace 模式加入 tailnet，再啟動 ASP.NET Core。
# 需要的環境變數（由 Cloud Run 從 Secret Manager 注入）：
#   TS_AUTHKEY   Tailscale OAuth client secret（scope: auth_keys）
#   TS_HOSTNAME  例如 hdm-staging / hdm-prod
#   TS_TAGS      例如 tag:hdm-cloud（必須是 OAuth client 允許的 tag）
set -eu

TS_SOCKET=/tmp/tailscaled.sock

if [ -n "${TS_AUTHKEY:-}" ]; then
  # --state=mem: 不寫磁碟；搭配 ephemeral，容器結束後節點會自動從 tailnet 移除
  /usr/local/bin/tailscaled \
    --tun=userspace-networking \
    --socks5-server=localhost:1055 \
    --state=mem: \
    --socket="$TS_SOCKET" &

  tries=0
  until /usr/local/bin/tailscale --socket="$TS_SOCKET" up \
      --auth-key="${TS_AUTHKEY}?ephemeral=true&preauthorized=true" \
      --advertise-tags="${TS_TAGS:-tag:hdm-cloud}" \
      --hostname="${TS_HOSTNAME:-hdm}" \
      --timeout=15s; do
    tries=$((tries + 1))
    if [ "$tries" -ge 3 ]; then
      # 連不上 tailnet 時仍啟動網站：HA 區塊會顯示「暫時無法連線」，其餘功能可用
      echo "[start.sh] tailscale up 失敗，網站將在無 HA 連線下啟動" >&2
      break
    fi
    sleep 2
  done
else
  echo "[start.sh] 未設定 TS_AUTHKEY，略過 Tailscale（本機或 CI 測試用）" >&2
fi

exec dotnet /app/HomeDeviceManageMVC_NET100.dll
