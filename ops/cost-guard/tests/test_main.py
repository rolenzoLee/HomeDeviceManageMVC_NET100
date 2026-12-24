import base64
import json

import pytest

import main
from main import Config, decide, handle, parse_push

CONFIG = Config(project="p", sql_instances=("hdm-pg",), budget_display_name="hdm-cost-guard", dry_run=False)


def envelope(payload) -> dict:
    data = base64.b64encode(json.dumps(payload).encode()).decode()
    return {"message": {"data": data, "messageId": "1"}, "subscription": "s"}


def alert(cost, budget=150.0, name="hdm-cost-guard") -> dict:
    return {"budgetDisplayName": name, "costAmount": cost, "budgetAmount": budget, "currencyCode": "TWD"}


class FakeResponse:
    def __init__(self, body=None, status=200):
        self._body = body or {}
        self.status_code = status

    def json(self):
        return self._body

    def raise_for_status(self):
        if self.status_code >= 400:
            raise RuntimeError(f"HTTP {self.status_code}")


class FakeSession:
    def __init__(self, policy="ALWAYS", patch_status=200):
        self.policy = policy
        self.patch_status = patch_status
        self.patches = []

    def get(self, url, timeout):
        return FakeResponse({"settings": {"activationPolicy": self.policy}})

    def patch(self, url, json, timeout):
        self.patches.append((url, json))
        return FakeResponse(status=self.patch_status)


# ---- decide ----

def test_below_threshold_does_nothing():
    assert decide(alert(149.99), CONFIG).act is False


def test_at_threshold_acts():
    assert decide(alert(150), CONFIG).act is True


def test_trigger_ratio_lowers_threshold():
    config = Config(project="p", sql_instances=("x",), trigger_ratio=0.5)
    assert decide(alert(75), config).act is True
    assert decide(alert(74), config).act is False


def test_other_budget_is_ignored():
    assert decide(alert(9999, name="other"), CONFIG).act is False


def test_no_budget_filter_accepts_any_budget():
    config = Config(project="p", sql_instances=("x",))
    assert decide(alert(9999, name="other"), config).act is True


@pytest.mark.parametrize("payload", [
    {"budgetDisplayName": "hdm-cost-guard"},
    {"budgetDisplayName": "hdm-cost-guard", "costAmount": "abc", "budgetAmount": 1},
    {"budgetDisplayName": "hdm-cost-guard", "costAmount": 1, "budgetAmount": 0},
])
def test_incomplete_or_invalid_amounts_do_nothing(payload):
    assert decide(payload, CONFIG).act is False


# ---- parse_push ----

@pytest.mark.parametrize("bad", [
    None,
    {},
    {"message": {}},
    {"message": {"data": "!!!not-base64"}},
    {"message": {"data": base64.b64encode(b"not json").decode()}},
    {"message": {"data": base64.b64encode(b"[1,2]").decode()}},
])
def test_parse_push_rejects_malformed(bad):
    with pytest.raises(ValueError):
        parse_push(bad)


def test_parse_push_decodes_payload():
    assert parse_push(envelope(alert(1)))["costAmount"] == 1


# ---- handle ----

def test_handle_stops_instance_when_over_budget():
    session = FakeSession()
    body, status = handle(envelope(alert(200)), CONFIG, lambda: session)
    assert status == 200
    assert session.patches == [(
        "https://sqladmin.googleapis.com/v1/projects/p/instances/hdm-pg",
        {"settings": {"activationPolicy": "NEVER"}},
    )]


def test_handle_dry_run_does_not_patch():
    session = FakeSession()
    config = Config(project="p", sql_instances=("hdm-pg",), dry_run=True)
    handle(envelope(alert(200)), config, lambda: session)
    assert session.patches == []


def test_handle_skips_already_stopped_instance():
    session = FakeSession(policy="NEVER")
    handle(envelope(alert(200)), CONFIG, lambda: session)
    assert session.patches == []


def test_handle_under_budget_never_calls_api():
    def explode():
        raise AssertionError("不該建立 API session")
    assert handle(envelope(alert(10)), CONFIG, explode) == ("ok", 200)


def test_handle_ignores_malformed_message_with_2xx():
    assert handle({"nope": 1}, CONFIG, None)[1] == 204


def test_handle_api_failure_propagates_so_pubsub_retries():
    session = FakeSession(patch_status=403)
    with pytest.raises(RuntimeError):
        handle(envelope(alert(200)), CONFIG, lambda: session)


def test_handle_stops_every_configured_instance():
    session = FakeSession()
    config = Config(project="p", sql_instances=("a", "b"), dry_run=False)
    handle(envelope(alert(200)), config, lambda: session)
    assert [url.rsplit("/", 1)[1] for url, _ in session.patches] == ["a", "b"]


# ---- Config ----

def test_config_from_env_defaults_to_dry_run():
    config = Config.from_env({"GCP_PROJECT": "p", "SQL_INSTANCES": "hdm-pg, other "})
    assert config.dry_run is True
    assert config.sql_instances == ("hdm-pg", "other")


def test_config_dry_run_false():
    assert Config.from_env({"GCP_PROJECT": "p", "SQL_INSTANCES": "x", "DRY_RUN": "False"}).dry_run is False


def test_config_requires_project_and_instances():
    with pytest.raises(ValueError):
        Config.from_env({"GCP_PROJECT": "p"})


def test_http_entry_point(monkeypatch):
    monkeypatch.setenv("GCP_PROJECT", "p")
    monkeypatch.setenv("SQL_INSTANCES", "hdm-pg")

    class Req:
        def get_json(self, silent):
            return envelope(alert(1))

    assert main.on_budget_push(Req()) == ("ok", 200)
