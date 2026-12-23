//! Builds the stub of the host's library, which the plugin is linked against. The real library is on the host.

use std::env;
use std::path::PathBuf;

fn main() {
    println!("cargo::rerun-if-changed=stub.c");
    if env::var_os("CARGO_FEATURE_HARNESS").is_some() {
        return;
    }
    let target = env::var("CARGO_CFG_TARGET_OS").unwrap_or_default();
    assert_eq!(
        target, "linux",
        "a Reeve plugin runs on Linux; for tests elsewhere enable the feature `harness`"
    );
    let directory = PathBuf::from(env::var_os("OUT_DIR").expect("cargo sets OUT_DIR"));
    let library = directory.join("libreeve.so.1");
    let mut compiler = cc::Build::new().get_compiler().to_command();
    compiler
        .args(["-shared", "-nostdlib", "-Wl,-soname,libreeve.so.1", "-o"])
        .arg(&library)
        .arg("stub.c");
    let status = compiler
        .status()
        .expect("the C compiler that links the plugin cannot be started");
    assert!(status.success(), "the stub of libreeve.so.1 cannot be built");
    std::fs::copy(&library, directory.join("libreeve.so")).expect("the stub cannot be copied");
    println!("cargo::rustc-link-search=native={}", directory.display());
    println!("cargo::rustc-link-lib=dylib=reeve");
}
