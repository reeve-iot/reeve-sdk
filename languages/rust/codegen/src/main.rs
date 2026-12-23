//! Writes the typed part of the crate from `native/operations.json`. With `check` it only says whether the files are
//! up to date.

mod emit;
mod model;

use std::error::Error;
use std::fs;
use std::io::Write;
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};

fn main() -> Result<(), Box<dyn Error>> {
    let workspace = Path::new(env!("CARGO_MANIFEST_DIR")).join("..");
    let check = std::env::args().nth(1).is_some_and(|argument| argument == "check");
    let source = workspace.join("../../native/operations.json");
    let api = model::read(&serde_json::from_str(&fs::read_to_string(source)?)?)?;
    let target = workspace.join("reeve-plugin/src");
    let files: [(PathBuf, String); 4] = [
        (target.join("records.rs"), emit::records(&api)),
        (target.join("codes.rs"), emit::codes(&api)),
        (target.join("operations.rs"), emit::operations(&api)),
        (target.join("harness/scopes.rs"), emit::scopes(&api)),
    ];
    let mut stale = false;
    for (path, text) in files {
        let text = formatted(&workspace, &text)?;
        if check {
            if fs::read_to_string(&path).unwrap_or_default() != text {
                eprintln!("{} is out of date", path.display());
                stale = true;
            }
        } else {
            fs::write(&path, text)?;
        }
    }
    if stale {
        return Err("run `cargo run -p codegen` in languages/rust and commit the result".into());
    }
    Ok(())
}

fn formatted(workspace: &Path, text: &str) -> Result<String, Box<dyn Error>> {
    let mut rustfmt = Command::new("rustfmt")
        .args(["--edition", "2024", "--config-path"])
        .arg(workspace)
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .spawn()?;
    rustfmt
        .stdin
        .take()
        .ok_or("rustfmt takes no input")?
        .write_all(text.as_bytes())?;
    let output = rustfmt.wait_with_output()?;
    if !output.status.success() {
        return Err("rustfmt refused the generated text".into());
    }
    Ok(String::from_utf8(output.stdout)?)
}
