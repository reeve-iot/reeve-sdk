use std::sync::Arc;
use std::time::Duration;

use serde::de::DeserializeOwned;
use serde_json::Value;

use crate::plugin::Call;
use crate::records::{
    ActionFlowSubmitRequest, ConfigFlowStep, ConfigFlowStepMode, ConfigFlowSubmitRequest, FlowResultKind,
    FlowSubmitResponse, OAuth2StepDefinition, PluginConfigField, RepairFlowStartRequest, RepairFlowSubmitRequest,
};
use crate::{CallHost, Error, Plugin, PluginType, Result, codes, json};

type StartRepair<P> =
    Box<dyn Fn(Option<&Arc<P>>, &CallHost<'_>, RepairFlowStartRequest) -> Result<ConfigFlowStep> + Send + Sync>;
type SubmitRepair<P> =
    Box<dyn Fn(Option<&Arc<P>>, &CallHost<'_>, RepairFlowSubmitRequest) -> Result<FlowSubmitResponse> + Send + Sync>;

pub(crate) struct Repair<P> {
    start: StartRepair<P>,
    submit: SubmitRepair<P>,
}

impl ConfigFlowStep {
    /// A form with fields to fill in.
    #[must_use]
    pub fn form(
        id: impl Into<String>,
        title: impl Into<String>,
        fields: impl IntoIterator<Item = PluginConfigField>,
    ) -> Self {
        Self::new(id, title, ConfigFlowStepMode::Form).with_fields(fields)
    }

    /// A text with a button to go on.
    #[must_use]
    pub fn info(id: impl Into<String>, title: impl Into<String>, text: impl Into<String>) -> Self {
        Self::new(id, title, ConfigFlowStepMode::InfoMessage).with_description(text)
    }

    /// A step that is submitted again and again, for example until somebody has pressed a button on the device.
    #[must_use]
    pub fn polling(id: impl Into<String>, title: impl Into<String>, interval: Duration) -> Self {
        Self::new(id, title, ConfigFlowStepMode::Polling).with_poll_interval_ms(milliseconds(interval))
    }

    /// A step that is submitted by itself at once, for a short check.
    #[must_use]
    pub fn validate(id: impl Into<String>, title: impl Into<String>) -> Self {
        Self::new(id, title, ConfigFlowStepMode::Validate)
    }

    /// A sign-in with the vendor. The next submit has the tokens in [`ConfigFlowSubmitRequest::oauth`].
    #[must_use]
    pub fn oauth2(id: impl Into<String>, title: impl Into<String>, definition: OAuth2StepDefinition) -> Self {
        Self::new(id, title, ConfigFlowStepMode::OAuth2).with_oauth2_definition(definition)
    }
}

impl FlowSubmitResponse {
    /// Goes on with another step.
    #[must_use]
    pub fn next(step: ConfigFlowStep) -> Self {
        Self::new(FlowResultKind::Next).with_step(step)
    }

    /// Ends a config flow with the configuration of the new instance.
    #[must_use]
    pub fn finish_with(config: impl IntoIterator<Item = (impl Into<String>, impl Into<Value>)>) -> Self {
        Self::finish().with_final_config(config)
    }

    /// Ends a repair or an action.
    #[must_use]
    pub fn finish() -> Self {
        Self::new(FlowResultKind::Finish)
    }

    /// Shows the same step again with a message that says what is wrong with the answers.
    #[must_use]
    pub fn retry(message: impl Into<String>) -> Self {
        Self::new(FlowResultKind::Retry).with_message(message)
    }

    /// Ends the flow with a failure that people read.
    #[must_use]
    pub fn error(message: impl Into<String>) -> Self {
        Self::new(FlowResultKind::Error).with_message(message)
    }

    /// Asks for the step `step_id` again after `interval`.
    #[must_use]
    pub fn poll(step_id: impl Into<String>, interval: Duration) -> Self {
        Self::new(FlowResultKind::Poll)
            .with_step_id(step_id)
            .with_interval_ms(milliseconds(interval))
    }
}

fn milliseconds(time: Duration) -> i32 {
    i32::try_from(time.as_millis()).unwrap_or(i32::MAX)
}

macro_rules! typed_answers {
    ($($request:ty),*) => {$(
        impl $request {
            /// Reads the answers to the step into a type whose fields are named like the fields of the form.
            pub fn read_answers<T: DeserializeOwned>(&self) -> Result<T> {
                json::convert(&format!("the answers to '{}'", self.step_id), &self.answers)
            }
        }
    )*};
}

typed_answers!(
    ActionFlowSubmitRequest,
    ConfigFlowSubmitRequest,
    RepairFlowSubmitRequest
);

impl<P: Plugin> PluginType<P> {
    /// Adds a repair flow, which an [issue](crate::records::IssueReport::repair_flow_id) names. `start` gives its first
    /// step and `submit` takes the answers. Both get the instance if it is running.
    #[must_use]
    pub fn repair_flow(
        mut self,
        repair_flow_id: &str,
        start: impl Fn(Option<&Arc<P>>, &CallHost<'_>, RepairFlowStartRequest) -> Result<ConfigFlowStep>
        + Send
        + Sync
        + 'static,
        submit: impl Fn(Option<&Arc<P>>, &CallHost<'_>, RepairFlowSubmitRequest) -> Result<FlowSubmitResponse>
        + Send
        + Sync
        + 'static,
    ) -> Self {
        let repair = Repair {
            start: Box::new(start),
            submit: Box::new(submit),
        };
        self.repairs.insert(repair_flow_id.to_owned(), repair);
        let ids: Vec<&String> = self.repairs.keys().collect();
        let ids = serde_json::json!(ids);
        self.fact("repairFlowIds", ids)
            .on("repair_flow.start", |call| {
                let request: RepairFlowStartRequest = call.read()?;
                (repair_of(call, &request.repair_flow_id)?.start)(call.instance, call.host, request)
            })
            .on("repair_flow.submit", |call| {
                let request: RepairFlowSubmitRequest = call.read()?;
                (repair_of(call, &request.repair_flow_id)?.submit)(call.instance, call.host, request)
            })
    }
}

fn repair_of<'a, P: Plugin>(call: &Call<'a, P>, id: &str) -> Result<&'a Repair<P>> {
    let missing = || Error::coded(codes::NOT_SUPPORTED, format!("the plugin has no repair flow '{id}'"));
    call.plugin.repairs.get(id).ok_or_else(missing)
}
