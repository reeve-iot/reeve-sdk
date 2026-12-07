//! Reeve WASM plugin SDK example — Rust workflow-block "Hello".
//!
//! The simplest plugin kind: a pure `inputs → outputs` transform with no host
//! capabilities. This repository's CI builds this example for wasm32-unknown-unknown and checks its exports. The
//! platform keeps a pre-built test fixture, `backend/tests/Fixtures/wasm/workflow-block-hello.wasm` in
//! https://github.com/reeve-iot/reeve, which is built from this crate.
//!
//! Wire contract (the `reeve:plugin@1.0.0` workflow-block world):
//!
//!   describe (export): output = a PluginDescriptor with one block "hello"
//!   execute  (export): input  = { "blockTypeId": "hello", "inputs": { "name": "<value>" } }
//!                      output = { "outputs": { "greeting": "Hello, <value>!" } }
//!                      error  = unknown blockTypeId or missing "name" input
//!
//! Build:
//!   cargo build --release --target wasm32-unknown-unknown
//! → target/wasm32-unknown-unknown/release/reeve_example_workflow_block_hello.wasm

use extism_pdk::{plugin_fn, FnResult};
use reeve_plugin_sdk::{
    descriptor::{BlockDescriptor, PluginDescriptor, PortDef},
    export::{BlockExecuteInput, BlockExecuteOutput},
};

const BLOCK_TYPE_ID: &str = "hello";

/// Report static metadata: one idempotent "hello" block (String name → String greeting).
#[plugin_fn]
pub fn describe() -> FnResult<String> {
    let block = BlockDescriptor {
        block_type_id: BLOCK_TYPE_ID.into(),
        display_name: "Hello".into(),
        description: Some("Greets a name.".into()),
        category: Some("Example".into()),
        inputs: vec![PortDef::required("name", "Name", "String")],
        outputs: vec![PortDef::required("greeting", "Greeting", "String")],
        is_idempotent: true,
    };
    let descriptor = PluginDescriptor::block("Hello", vec![block]);
    Ok(serde_json::to_string(&descriptor)?)
}

/// Execute the "hello" block: greeting = "Hello, " + name + "!".
#[plugin_fn]
pub fn execute(input: String) -> FnResult<String> {
    let request: BlockExecuteInput = serde_json::from_str(&input)?;

    if request.block_type_id != BLOCK_TYPE_ID {
        return Err(extism_pdk::Error::msg(format!(
            "unknown blockTypeId: {}",
            request.block_type_id
        ))
        .into());
    }

    let name = request.require_str("name")?;
    let output = BlockExecuteOutput::new().with("greeting", format!("Hello, {name}!"));
    Ok(output.to_json()?)
}
