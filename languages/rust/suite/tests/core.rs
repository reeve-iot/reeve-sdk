//! The life of a plugin across the C interface.

use std::sync::Arc;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc::channel;
use std::time::Duration;

use reeve_plugin::harness::Harness;
use reeve_plugin::{Error, Host, Level, Plugin, PluginType, Result, plugin};
use serde::Deserialize;
use serde_json::{Value, json};

#[derive(Deserialize)]
struct Config {
    address: String,
    port: u16,
}

struct Lamp {
    host: Host,
    config: Config,
    running: AtomicBool,
}

impl Plugin for Lamp {
    type Config = Config;

    fn create(host: Host, config: Config) -> Result<Self> {
        if config.address == "nowhere" {
            return Err(Error::coded("NO_ADDRESS", "the address is not known"));
        }
        assert_ne!(config.port, 0, "port 0");
        Ok(Self {
            host,
            config,
            running: AtomicBool::new(false),
        })
    }

    fn start(self: &Arc<Self>) -> Result<()> {
        self.running.store(true, Ordering::SeqCst);
        self.host.info(format!("started at {}", self.config.address));
        let lamp = self.clone();
        std::thread::spawn(move || -> Result<()> {
            lamp.host
                .call::<_, ()>("test.seen", &json!({ "port": lamp.config.port }))?;
            if lamp.host.wait_cancelled(Duration::from_secs(60)) {
                lamp.host.call::<_, ()>("test.ended", &())?;
            }
            Ok(())
        });
        Ok(())
    }

    fn stop(&self) -> Result<()> {
        self.running.store(false, Ordering::SeqCst);
        Err(Error::new("the lamp is stuck"))
    }
}

fn lamp() -> PluginType<Lamp> {
    plugin("lamp")
        .on_instance("test.running", |lamp: &Lamp, _, (): ()| {
            Ok(lamp.running.load(Ordering::SeqCst))
        })
        .on_instance("test.panic", |_: &Lamp, _, name: String| -> Result<()> {
            panic!("no {name}")
        })
        .on_type("test.sum", |_, numbers: Vec<i64>| Ok(numbers.iter().sum::<i64>()))
        .on_type("test.fail", |_, (): ()| -> Result<()> {
            Err(Error::coded("NOT_NOW", "try later").with_details(json!({ "minutes": 5 })))
        })
        .on_type("test.ask", |host, question: Value| {
            host.call::<_, Value>("test.question", &question)
        })
        .on_instance("test.wait", |lamp: &Lamp, host, (): ()| {
            let given_up = host.wait_cancelled(Duration::from_secs(60));
            Ok((given_up, lamp.host.is_cancelled()))
        })
}

fn config() -> Value {
    json!({ "address": "10.0.0.1", "port": 80 })
}

#[test]
fn the_registered_operations_are_the_capabilities() {
    let harness = Harness::new(
        plugin::<Lamp>("lamp")
            .on_type("b", |_, (): ()| Ok(()))
            .on_type("a", |_, (): ()| Ok(())),
    );
    assert_eq!(harness.type_id(), "lamp");
    assert_eq!(harness.operations(), ["a", "b"]);
}

#[test]
fn an_instance_lives_from_create_to_drop() {
    let harness = Harness::new(lamp());
    let instance = harness.create(config());
    assert!(!instance.call::<_, bool>("test.running", &()).unwrap());
    instance.start().unwrap();
    assert!(instance.call::<_, bool>("test.running", &()).unwrap());
    assert_eq!(harness.wait_asked::<Value>("test.seen", 1), [json!({ "port": 80 })]);
    assert_eq!(harness.log(), [(Level::Info, String::from("started at 10.0.0.1"))]);
    assert_eq!(instance.stop().unwrap_err().message(), "the lamp is stuck");
    harness.wait_asked::<()>("test.ended", 1);
}

#[test]
fn a_refused_configuration_says_why() {
    let harness = Harness::new(lamp());
    let refused = |configuration| harness.create(configuration).start().unwrap_err();
    let nowhere = refused(json!({ "address": "nowhere", "port": 1 }));
    assert_eq!(nowhere.code(), Some("NO_ADDRESS"));
    let panicked = refused(json!({ "address": "a", "port": 0 }));
    assert!(panicked.message().contains("port 0"), "{panicked}");
    let unreadable = refused(json!({ "address": "a", "port": "hunter2" }));
    assert!(unreadable.message().contains("'port'"), "{unreadable}");
    assert!(!unreadable.message().contains("hunter2"), "{unreadable}");
}

#[test]
fn a_panic_fails_only_its_call() {
    let harness = Harness::new(lamp());
    let instance = harness.create(config());
    let error = instance.call::<_, ()>("test.panic", "bulb").unwrap_err();
    assert_eq!(error.message(), "the plugin panicked: no bulb");
    assert!(!instance.call::<_, bool>("test.running", &()).unwrap());
}

#[test]
fn failures_carry_code_message_and_details() {
    let error = Harness::new(lamp()).call::<_, ()>("test.fail", &()).unwrap_err();
    assert_eq!(error.code(), Some("NOT_NOW"));
    assert_eq!(error.message(), "try later");
    assert_eq!(error.details(), Some(&json!({ "minutes": 5 })));
}

#[test]
fn answers_and_failures_of_the_host_arrive_in_the_plugin() {
    let harness = Harness::new(lamp());
    harness.answer("test.question", |question: String| match question.as_str() {
        "nul" => Ok(String::from("a\0b")),
        "why" => Err(Error::coded("NO_IDEA", "nobody knows").with_details(json!([1]))),
        other => Ok(format!("ż {other}")),
    });
    assert_eq!(harness.call::<_, String>("test.ask", "ó").unwrap(), "ż ó");
    assert_eq!(harness.call::<_, String>("test.ask", "nul").unwrap(), "a\0b");
    let error = harness.call::<_, String>("test.ask", "why").unwrap_err();
    assert_eq!(error, Error::coded("NO_IDEA", "nobody knows").with_details(json!([1])));
}

#[test]
fn a_call_is_given_up_without_its_instance() {
    let harness = Harness::new(lamp());
    let instance = harness.create(config());
    let running = instance.begin::<_, (bool, bool)>("test.wait", &());
    running.cancel();
    assert_eq!(running.wait().unwrap(), (true, false));
}

#[test]
fn an_operation_nobody_registered_is_refused() {
    let harness = Harness::new(lamp());
    let error = harness.call::<_, ()>("test.other", &()).unwrap_err();
    assert_eq!(error.code(), Some("OPERATION_UNKNOWN"));
}

#[test]
fn an_unreadable_request_is_refused_without_its_values() {
    let error = Harness::new(lamp())
        .call::<_, i64>("test.sum", &["hunter2"])
        .unwrap_err();
    assert!(error.message().contains("test.sum"), "{error}");
    assert!(!error.message().contains("hunter2"), "{error}");
}

#[test]
fn a_host_that_has_ended_answers_with_an_error() {
    let (keep, kept) = std::sync::mpsc::channel();
    let harness = Harness::new(plugin::<Lamp>("lamp").on_instance("test.keep", move |lamp, _, (): ()| {
        keep.send(lamp.host.clone())?;
        Ok(())
    }));
    let instance = harness.create(config());
    instance.call::<_, ()>("test.keep", &()).unwrap();
    let host = kept.recv().unwrap();
    host.call::<_, ()>("test.question", &()).unwrap();
    drop(instance);
    let error = host.call::<_, ()>("test.question", &()).unwrap_err();
    assert_eq!(error.code(), Some(reeve_plugin::codes::INVALID_STATE));
    assert!(host.is_cancelled());
}

struct Lingering {
    entered: std::sync::mpsc::Receiver<()>,
    finished: Arc<AtomicBool>,
}

fn lingering() -> (Harness, Lingering) {
    let (enter, entered) = channel();
    let finished = Arc::new(AtomicBool::new(false));
    let done = finished.clone();
    let harness = Harness::new(plugin::<()>("lingering").on_type("test.linger", move |host, (): ()| {
        enter.send(())?;
        host.wait_cancelled(Duration::from_secs(60));
        done.store(true, Ordering::SeqCst);
        Ok(())
    }));
    (harness, Lingering { entered, finished })
}

#[test]
fn a_dropped_instance_gives_its_calls_up_and_waits_for_them() {
    let (harness, lingering) = lingering();
    let instance = harness.create(json!({}));
    let running = instance.begin::<_, ()>("test.linger", &());
    lingering.entered.recv().unwrap();
    drop(instance);
    assert!(lingering.finished.load(Ordering::SeqCst));
    running.wait().unwrap();
}

#[test]
fn a_dropped_harness_gives_its_calls_up_and_waits_for_them() {
    let (harness, lingering) = lingering();
    let running = harness.begin::<_, ()>("test.linger", &());
    lingering.entered.recv().unwrap();
    drop(harness);
    assert!(lingering.finished.load(Ordering::SeqCst));
    running.wait().unwrap();
}

#[test]
fn what_a_plugin_registers_outlives_its_run() {
    let used_by_a_late_call = Arc::new(());
    let kept = Arc::downgrade(&used_by_a_late_call);
    let harness = Harness::new(plugin::<()>("late").on_type("test.late", move |_, (): ()| {
        let _ = &used_by_a_late_call;
        Ok(())
    }));
    drop(harness);
    assert!(kept.upgrade().is_some());
}
