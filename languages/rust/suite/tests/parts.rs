//! The parts that a plugin is made of.

use std::time::Duration;

use reeve_plugin::harness::Harness;
use reeve_plugin::records::*;
use reeve_plugin::uuid::Uuid;
use reeve_plugin::{Error, Result, codes, plugin};
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};

#[derive(Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Inputs {
    mired: f64,
}

#[derive(Serialize)]
#[serde(rename_all = "PascalCase")]
struct Outputs {
    kelvin: f64,
}

fn run(harness: &Harness, block: &str, inputs: Value) -> Result<Value> {
    let request = json!({
        "blockTypeId": block,
        "inputs": inputs,
        "executionId": "00000000-0000-0000-0000-000000000001",
        "userId": "00000000-0000-0000-0000-000000000002",
        "declaredOutputs": ["Kelvin"],
        "hostTime": "2026-01-01T00:00:00Z",
    });
    harness.call("block.execute", &request)
}

fn blocks() -> Harness {
    Harness::new(
        plugin::<()>("blocks")
            .block("blocks.kelvin", |_, inputs: Inputs| match inputs.mired {
                0.0 => Err(Error::coded("NO_COLOR", "0 is no color temperature")),
                mired => Ok(Outputs {
                    kelvin: 1_000_000.0 / mired,
                }),
            })
            .block("blocks.rename", |run, (): ()| {
                let details = run.script_devices_get(&DeviceIdRequest::new(run.request.user_id))?;
                Ok(json!({ "Name": details.friendly_name }))
            })
            .block("blocks.ring", |_, (): ()| Ok(())),
    )
}

#[test]
fn a_block_gets_inputs_and_gives_outputs() {
    let outputs = run(&blocks(), "blocks.kelvin", json!({ "Mired": 250 })).unwrap();
    assert_eq!(outputs, json!({ "outputs": { "Kelvin": 4000.0 } }));
}

#[test]
fn a_block_may_do_without_inputs_and_outputs() {
    for inputs in [json!({}), json!({ "Volume": 3 })] {
        assert_eq!(run(&blocks(), "blocks.ring", inputs).unwrap(), json!({ "outputs": {} }));
    }
}

#[test]
fn the_code_of_a_failed_block_reaches_the_workflow() {
    let harness = blocks();
    let error = run(&harness, "blocks.kelvin", json!({ "Mired": 0 })).unwrap_err();
    assert_eq!(error.code(), Some("NO_COLOR"));
    assert_eq!(
        error.details(),
        Some(&json!({ "kind": "Coded", "workflowCode": "NO_COLOR" }))
    );
    let error = run(&harness, "blocks.kelvin", json!({ "Mired": "warm" })).unwrap_err();
    assert!(error.message().contains("'Mired'"), "{error}");
    assert_eq!(error.details(), Some(&json!({})));
    let error = run(&harness, "blocks.other", json!({})).unwrap_err();
    assert!(error.message().contains("blocks.other"), "{error}");
}

#[test]
fn a_block_asks_with_the_host_of_its_run() {
    let harness = blocks();
    harness.answer("script.devices.get", |_: DeviceIdRequest| -> Result<Value> {
        Err(Error::coded(codes::INVALID_OPERATION, "there is no such device"))
    });
    let error = run(&harness, "blocks.rename", json!({})).unwrap_err();
    assert_eq!(error.message(), "there is no such device");
}

#[test]
fn a_config_flow_goes_from_the_first_step_to_the_configuration() {
    #[derive(Deserialize)]
    struct Login {
        user: String,
    }
    let harness = Harness::new(
        plugin::<()>("cloud")
            .config_flow_start(|_| {
                let user = PluginConfigField::new("user", "User", PluginConfigFieldType::Text, true, false);
                Ok(ConfigFlowStep::form("login", "Sign in", [user]))
            })
            .config_flow_submit(|_, request| {
                let login: Login = request.read_answers()?;
                Ok(match login.user.as_str() {
                    "" => FlowSubmitResponse::retry("Say who you are."),
                    "slow" => FlowSubmitResponse::poll("login", Duration::from_secs(2)),
                    user => FlowSubmitResponse::finish_with([("user", user)]),
                })
            }),
    );
    let step: ConfigFlowStep = harness.call("config_flow.start", &()).unwrap();
    assert_eq!(step.fields.unwrap()[0].name, "user");
    let submit = |user: &str| {
        let steps: [(&str, _); 0] = [];
        let request = ConfigFlowSubmitRequest::new("flow", Default::default(), "login", [("user", user)], steps);
        harness.call::<_, Value>("config_flow.submit", &request).unwrap()
    };
    assert_eq!(submit(""), json!({ "kind": "Retry", "message": "Say who you are." }));
    assert_eq!(
        submit("slow"),
        json!({ "kind": "Poll", "stepId": "login", "intervalMs": 2000 })
    );
    assert_eq!(
        submit("ann"),
        json!({ "kind": "Finish", "finalConfig": { "user": "ann" } })
    );
}

#[test]
fn a_repair_flow_runs_with_and_without_an_instance() {
    let harness = Harness::new(plugin::<()>("cloud").repair_flow(
        "sign-in",
        |instance, _, request| {
            assert_eq!(request.repair_flow_id, "sign-in");
            let title = if instance.is_some() { "running" } else { "stopped" };
            Ok(ConfigFlowStep::validate("again", title))
        },
        |_, _, _| Ok(FlowSubmitResponse::finish()),
    ));
    let start = RepairFlowStartRequest::new("sign-in");
    let title = |step: ConfigFlowStep| step.title;
    assert_eq!(harness.call("repair_flow.start", &start).map(title).unwrap(), "stopped");
    let instance = harness.create(json!({}));
    assert_eq!(
        instance.call("repair_flow.start", &start).map(title).unwrap(),
        "running"
    );
    let other = RepairFlowStartRequest::new("other");
    let error = harness.call::<_, Value>("repair_flow.start", &other).unwrap_err();
    assert_eq!(error.code(), Some(codes::NOT_SUPPORTED));
    assert_eq!(harness.facts()["repairFlowIds"], json!(["sign-in"]));
}

#[test]
fn an_alert_reaches_its_subscriber() {
    let harness = Harness::new(plugin::<()>("siren").alert_subscriber("siren", |host, delivery| {
        host.info(format!(
            "{} {}",
            delivery.subscription_id.as_u128(),
            delivery.alert.message
        ));
        Ok(())
    }));
    let alert = json!({
        "issueId": "00000000-0000-0000-0000-000000000001",
        "pluginInstanceId": "00000000-0000-0000-0000-000000000002",
        "code": "LEAK",
        "severity": "Critical",
        "message": "Water!",
        "raisedAtUtc": "2026-01-01T00:00:00Z",
    });
    let subscription = Uuid::from_u128(3);
    harness
        .call::<_, ()>("alert.subscribe", &AlertSubscribeRequest::new(subscription, "siren"))
        .unwrap();
    harness
        .call::<_, ()>(
            "alert.deliver",
            &json!({ "subscriptionId": subscription, "subscriber": "siren", "alert": alert }),
        )
        .unwrap();
    harness
        .call::<_, ()>(
            "alert.unsubscribe",
            &AlertUnsubscribeRequest::new(subscription, "siren"),
        )
        .unwrap();
    assert_eq!(harness.log()[0].1, "3 Water!");
    let error = harness
        .call::<_, ()>("alert.subscribe", &AlertSubscribeRequest::new(subscription, "bell"))
        .unwrap_err();
    assert_eq!(error.code(), Some(codes::NOT_SUPPORTED));
}

#[test]
fn the_facts_say_what_operations_cannot() {
    let harness = Harness::new(
        plugin::<()>("bridge")
            .discovery("bridge", |_, _| Ok(DiscoveryScanResponse::new([])))
            .onboarding(
                "matter",
                "Matter",
                |_, _| Ok(OnboardingContext::new()),
                |_, _, _| Ok(CommissionResult::new("1", "2", CommissionStatus::Commissioned)),
            )
            .output()
            .hidden_from_peers(),
    );
    let facts: NativePluginFacts = serde_json::from_value(harness.facts()).unwrap();
    let expected = NativePluginFacts::new()
        .with_discovery_provider_type("bridge")
        .with_onboarding_kind("matter")
        .with_onboarding_display_name("Matter")
        .with_is_output(true)
        .with_exposes_peer_calls(false);
    assert_eq!(facts, expected);
}
