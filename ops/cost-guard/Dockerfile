# 費用煞車服務：小型 Python HTTP 服務，接 Pub/Sub push
FROM python:3.13-slim

ENV PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1
WORKDIR /app

COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY main.py .

# 非 root 執行
RUN useradd --uid 10001 --create-home app
USER 10001

# Cloud Run 會注入 PORT
CMD ["sh", "-c", "exec functions-framework --target=on_budget_push --port=${PORT:-8080}"]
