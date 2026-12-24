"""費用自動煞車（cost guard）。

Cloud Billing 預算會定期把「本月目前花費」發佈到 Pub/Sub，Pub/Sub 再把訊息 push 到這個服務。
本月「抵免額折抵後的實付金額」達到門檻時，把 Cloud SQL 實例停掉（activationPolicy=NEVER），
避免抵免額用完後繼續扣卡。

刻意的設計：
- 只停 Cloud SQL：它是唯一 24 小時計費的資源；Cloud Run 沒有流量就不收費。
- 不自動解除帳單連結：那會讓所有服務停擺、資源可能被刪除，屬於人工決定。
- 冪等：預算一天會發好幾次通知，實例已停止就不再呼叫 API。
- 預設 DRY_RUN=true：只寫 log 不動作，演練確認後再改成 false。
"""

from __future__ import annotations

import base64
import binascii
import json
import os
from dataclasses import dataclass

import functions_framework
import google.auth
from google.auth.transport.requests import AuthorizedSession

SQLADMIN = "https://sqladmin.googleapis.com/v1"


@dataclass(frozen=True)
class Config:
    project: str
    sql_instances: tuple[str, ...]
    budget_display_name: str | None = None
    trigger_ratio: float = 1.0
    dry_run: bool = True

    @staticmethod
    def from_env(env: dict[str, str] | None = None) -> "Config":
        env = dict(os.environ if env is None else env)
        instances = tuple(i.strip() for i in env.get("SQL_INSTANCES", "").split(",") if i.strip())
        if not env.get("GCP_PROJECT") or not instances:
            raise ValueError("GCP_PROJECT 與 SQL_INSTANCES 必須設定")
        return Config(
            project=env["GCP_PROJECT"],
            sql_instances=instances,
            budget_display_name=env.get("BUDGET_DISPLAY_NAME") or None,
            trigger_ratio=float(env.get("TRIGGER_RATIO", "1.0")),
            dry_run=env.get("DRY_RUN", "true").strip().lower() != "false",
        )


@dataclass(frozen=True)
class Decision:
    act: bool
    reason: str


def parse_push(envelope: object) -> dict:
    """把 Pub/Sub push 的信封解開，回傳預算通知的 JSON；格式不對就丟 ValueError。"""
    if not isinstance(envelope, dict) or not isinstance(envelope.get("message"), dict):
        raise ValueError("不是 Pub/Sub push 訊息")
    data = envelope["message"].get("data")
    if not data:
        raise ValueError("訊息沒有 data")
    try:
        payload = json.loads(base64.b64decode(data, validate=True))
    except (binascii.Error, ValueError) as exc:
        raise ValueError(f"data 不是 base64 編碼的 JSON：{exc}") from exc
    if not isinstance(payload, dict):
        raise ValueError("data 不是 JSON 物件")
    return payload


def decide(payload: dict, config: Config) -> Decision:
    """純函式：依預算通知決定要不要煞車（方便單元測試）。"""
    name = payload.get("budgetDisplayName")
    if config.budget_display_name and name != config.budget_display_name:
        return Decision(False, f"不是要監看的預算（{name}）")
    try:
        cost = float(payload["costAmount"])
        budget = float(payload["budgetAmount"])
    except (KeyError, TypeError, ValueError):
        return Decision(False, "通知缺少 costAmount / budgetAmount")
    if budget <= 0:
        return Decision(False, "預算金額不是正數")
    limit = budget * config.trigger_ratio
    currency = payload.get("currencyCode", "")
    if cost < limit:
        return Decision(False, f"本月實付 {cost:.2f} {currency} 未達門檻 {limit:.2f}")
    return Decision(True, f"本月實付 {cost:.2f} {currency} 已達門檻 {limit:.2f}")


def stop_instance(session: AuthorizedSession, project: str, instance: str, dry_run: bool) -> str:
    """停止一個 Cloud SQL 實例；已停止就跳過。回傳結果說明。"""
    url = f"{SQLADMIN}/projects/{project}/instances/{instance}"
    current = session.get(url, timeout=30)
    current.raise_for_status()
    policy = current.json().get("settings", {}).get("activationPolicy")
    if policy == "NEVER":
        return "already-stopped"
    if dry_run:
        return "dry-run"
    resp = session.patch(url, json={"settings": {"activationPolicy": "NEVER"}}, timeout=30)
    resp.raise_for_status()
    return "stopping"


def log(severity: str, message: str, **fields: object) -> None:
    # Cloud Run 會把 stdout 的單行 JSON 當成結構化 log，severity 決定等級
    print(json.dumps({"severity": severity, "message": message, **fields}, ensure_ascii=False), flush=True)


def handle(envelope: object, config: Config, session_factory=None) -> tuple[str, int]:
    try:
        payload = parse_push(envelope)
    except ValueError as exc:
        # 回 2xx 讓 Pub/Sub 不再重送；壞訊息重送一百次也不會變好
        log("WARNING", "略過無法解析的訊息", error=str(exc))
        return "ignored", 204

    decision = decide(payload, config)
    if not decision.act:
        log("INFO", decision.reason, budget=payload.get("budgetDisplayName"))
        return "ok", 200

    session = (session_factory or _default_session)()
    results = {}
    for instance in config.sql_instances:
        results[instance] = stop_instance(session, config.project, instance, config.dry_run)
    # ALERT 等級方便在 Logs Explorer 一眼找到，也可以做成 log-based 告警
    log("ALERT", f"費用煞車：{decision.reason}", dry_run=config.dry_run, results=results)
    return "ok", 200


def _default_session() -> AuthorizedSession:
    credentials, _ = google.auth.default(scopes=["https://www.googleapis.com/auth/cloud-platform"])
    return AuthorizedSession(credentials)


@functions_framework.http
def on_budget_push(request):
    """Pub/Sub push 訂閱的進入點。呼叫 API 失敗時回 500，讓 Pub/Sub 稍後重試。"""
    return handle(request.get_json(silent=True), Config.from_env())
