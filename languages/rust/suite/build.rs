//! Compiles the C sources that the tests compare the crate with.

fn main() {
    println!("cargo::rerun-if-changed=c");
    println!("cargo::rerun-if-changed=../../../native/include/reeve.h");
    cc::Build::new()
        .include("../../../native/include")
        .file("c/layout.c")
        .warnings_into_errors(true)
        .extra_warnings(true)
        .compile("suite");
}
