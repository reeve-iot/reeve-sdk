use std::ops::Deref;

use serde::Serialize;
use serde::de::DeserializeOwned;
use serde_json::{Value, json};

use crate::plugin::Call;
use crate::records::{BlockExecuteRequest, BlockExecuteResponse, BlockFailureDetails, BlockFailureKind};
use crate::{CallHost, Error, Plugin, PluginType, Result, codes, json};

pub(crate) type RunBlock = Box<dyn Fn(&BlockRun<'_>) -> Result<BlockExecuteResponse> + Send + Sync>;

/// One run of a workflow block. It is a [`CallHost`] too, whose `script_…` methods act with the rights of the owner of the
/// workflow.
#[derive(Clone, Debug)]
pub struct BlockRun<'a> {
    host: CallHost<'a>,
    /// What the host sent for this run.
    pub request: BlockExecuteRequest,
}

impl<'a> Deref for BlockRun<'a> {
    type Target = CallHost<'a>;

    fn deref(&self) -> &CallHost<'a> {
        &self.host
    }
}

impl<P: Plugin> PluginType<P> {
    /// Adds a workflow block. `run` gets the inputs and gives the outputs, each as a type whose fields are named like
    /// the ports. `()` stands for no inputs and for no outputs.
    ///
    /// The [code](Error::coded) of a failure is the code that a workflow can match in its error handling.
    ///
    /// ```
    /// use reeve_plugin::{Error, PluginType};
    /// use serde::{Deserialize, Serialize};
    ///
    /// #[derive(Deserialize)]
    /// #[serde(rename_all = "PascalCase")]
    /// struct Inputs {
    ///     mired: f64,
    /// }
    ///
    /// #[derive(Serialize)]
    /// #[serde(rename_all = "PascalCase")]
    /// struct Outputs {
    ///     kelvin: f64,
    /// }
    ///
    /// fn with_block(plugin: PluginType<()>) -> PluginType<()> {
    ///     plugin.block("acme.kelvin", |_run, inputs: Inputs| {
    ///         if inputs.mired <= 0.0 {
    ///             return Err(Error::coded("NOT_A_COLOR_TEMPERATURE", "Mired must be more than 0."));
    ///         }
    ///         Ok(Outputs { kelvin: 1_000_000.0 / inputs.mired })
    ///     })
    /// }
    /// ```
    #[must_use]
    pub fn block<I, O>(
        mut self,
        block_type_id: &str,
        run: impl Fn(&BlockRun<'_>, I) -> Result<O> + Send + Sync + 'static,
    ) -> Self
    where
        I: DeserializeOwned,
        O: Serialize,
    {
        let what = format!("the inputs of '{block_type_id}'");
        let run = move |block: &BlockRun<'_>| {
            let outputs = run(block, json::convert(&what, &block.request.inputs)?)?;
            let outputs = match serde_json::to_value(outputs)? {
                Value::Null => json!({}),
                outputs => outputs,
            };
            json::convert("the outputs", &json!({ "outputs": outputs }))
        };
        self.blocks.insert(block_type_id.to_owned(), Box::new(run));
        self.on("block.execute", run_block)
    }
}

fn run_block<P: Plugin>(call: &Call<'_, P>) -> Result<BlockExecuteResponse> {
    let request: BlockExecuteRequest = call.read()?;
    let block = call.plugin.blocks.get(&request.block_type_id).ok_or_else(|| {
        let message = format!("the plugin has no block '{}'", request.block_type_id);
        Error::coded(codes::NOT_SUPPORTED, message)
    })?;
    let host = call.host.clone();
    block(&BlockRun { host, request }).map_err(for_the_workflow)
}

fn for_the_workflow(error: Error) -> Error {
    if error.details().is_some_and(|details| details.get("kind").is_some()) {
        return error;
    }
    let mut details = BlockFailureDetails::new();
    if let Some(code) = error.code() {
        details = details.with_kind(BlockFailureKind::Coded).with_workflow_code(code);
    }
    match serde_json::to_value(details) {
        Ok(details) => error.with_details(details),
        Err(_) => error,
    }
}
