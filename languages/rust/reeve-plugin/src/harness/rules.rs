use super::scopes::{OF_THE_HOST, OF_THE_PLUGIN};
use super::{optional, read_text, required};
use crate::records::NativePluginFacts;
use crate::{Error, Result, codes, sys};

const TOGETHER: &[&[&str]] = &[
    &["camera.session_open", "camera.session_signal", "camera.session_close"],
    &["drain.capture", "drain.restore"],
    &["notification.send", "notification.test"],
    &["onboarding.context", "onboarding.complete"],
];

const NEEDS: &[(&str, &[&str])] = &[
    ("action_flow.start", &["action_flow.submit", "menu.get"]),
    ("repair_flow.start", &["repair_flow.submit", "repairFlowIds"]),
    ("repairFlowIds", &["repair_flow.start", "repair_flow.submit"]),
    ("discovery.scan", &["discoveryProviderType"]),
    ("onboarding.context", &["onboardingKind", "onboardingDisplayName"]),
];

#[derive(Clone, Copy, PartialEq, Eq)]
pub(super) enum Scope {
    Instance,
    Type,
    Run,
}

impl Scope {
    pub(super) fn of_call(operation: &str, has_instance: bool) -> Self {
        let runs = |scopes: &[Self]| scopes.contains(&Self::Run);
        if has_instance {
            Self::Instance
        } else if scopes_of(OF_THE_PLUGIN, operation).is_some_and(runs) {
            Self::Run
        } else {
            Self::Type
        }
    }
}

fn scopes_of(operations: &[(&str, &'static [Scope])], operation: &str) -> Option<&'static [Scope]> {
    let mut operations = operations.iter();
    operations
        .find(|(name, _)| *name == operation)
        .map(|(_, scopes)| *scopes)
}

pub(super) fn names(plugin: &sys::reeve_plugin) -> Result<Vec<String>> {
    let mut names = Vec::new();
    let mut next = plugin.operations;
    while !next.is_null()
        && let Some(name) = optional("operations", unsafe { *next })?
    {
        names.push(name.to_owned());
        next = unsafe { next.add(1) };
    }
    Ok(names)
}

pub(super) fn check_plugin(plugin: *const sys::reeve_plugin) -> Result<()> {
    let refused = |message: String| Err(Error::coded(codes::INVALID_ARGUMENT, message));
    if plugin.is_null() {
        return refused(String::from("The plugin is NULL."));
    }
    let (size, needed) = (unsafe { (*plugin).struct_size }, size_of::<sys::reeve_plugin>());
    if (size as usize) < needed {
        return refused(format!("struct_size is {size}; a reeve_plugin has {needed} bytes."));
    }
    let plugin = unsafe { &*plugin };
    let is_complete = plugin.create.is_some()
        && plugin.start.is_some()
        && plugin.stop.is_some()
        && plugin.destroy.is_some()
        && plugin.call.is_some();
    if !is_complete {
        return refused(String::from("A function of the reeve_plugin is NULL."));
    }
    let facts = optional("facts_json", plugin.facts_json)?.unwrap_or("{}");
    let facts = read_text("facts_json", facts)?;
    required("plugin_type_id", plugin.plugin_type_id)?;
    check_what_it_has(&names(plugin)?, &facts)
}

fn check_what_it_has(operations: &[String], facts: &NativePluginFacts) -> Result<()> {
    let refused = |message: String| Err(Error::coded(codes::INVALID_OPERATION, message));
    if let Some(unknown) = operations.iter().find(|name| scopes_of(OF_THE_PLUGIN, name).is_none()) {
        return refused(format!(
            "The plugin answers the operation '{unknown}', which this version of Reeve does not know."
        ));
    }
    let is_named = |fact: &Option<String>| fact.as_ref().is_some_and(|fact| !fact.is_empty());
    let has = |name: &str| match name {
        "discoveryProviderType" => is_named(&facts.discovery_provider_type),
        "onboardingKind" => is_named(&facts.onboarding_kind),
        "onboardingDisplayName" => is_named(&facts.onboarding_display_name),
        "repairFlowIds" => facts.repair_flow_ids.as_ref().is_some_and(|ids| !ids.is_empty()),
        operation => operations.iter().any(|name| name == operation),
    };
    let groups = TOGETHER
        .iter()
        .flat_map(|group| group.iter().map(move |name| (*name, *group)));
    for (name, needed) in NEEDS.iter().copied().chain(groups) {
        if has(name)
            && let Some(missing) = needed.iter().find(|name| !has(name))
        {
            return refused(format!(
                "The plugin has '{name}', but not '{missing}', which belongs to it."
            ));
        }
    }
    Ok(())
}

pub(super) fn check_ask(scope: Scope, within: Option<&str>, operation: &str) -> Result<()> {
    let Some(scopes) = scopes_of(OF_THE_HOST, operation) else {
        let message = format!("This version of Reeve does not know the operation '{operation}'.");
        return Err(Error::coded(codes::OPERATION_UNKNOWN, message));
    };
    if !scopes.contains(&scope) {
        let whom = match scope {
            Scope::Instance => "an instance",
            Scope::Type => "the plugin type",
            Scope::Run => "a run of a block",
        };
        let message = format!("The operation {operation} cannot be used for {whom}.");
        return Err(Error::coded(codes::WRONG_SCOPE, message));
    }
    match within {
        Some(within) if scope == Scope::Type => check_ask_of_type(within, operation),
        _ => Ok(()),
    }
}

fn check_ask_of_type(within: &str, operation: &str) -> Result<()> {
    if operation.starts_with("device.") && !within.starts_with("repair_flow.") {
        let message =
            format!("The operation {operation} needs an instance. Without one only a repair flow can use it.");
        return Err(Error::coded(codes::WRONG_SCOPE, message));
    }
    if !["config_flow.start", "config_flow.ended", "repair_flow.start"].contains(&within) {
        return Ok(());
    }
    match operation.split('.').next() {
        Some("metrics") => Ok(()),
        Some("audit" | "data" | "device" | "host" | "issue") => Err(Error::coded(
            codes::INVALID_OPERATION,
            "The start and the end of a flow have no access to the host. Ask it while a step is answered.",
        )),
        _ => {
            let message = format!("The service of '{operation}' does not exist for this plugin.");
            Err(Error::coded(codes::SERVICE_UNAVAILABLE, message))
        }
    }
}
