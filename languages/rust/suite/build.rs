//! Compiles the C sources that the tests compare the crate with.

const SAMPLE: &str = "../../../samples/native-c";

const SAMPLE_CPP: &str = "../../../samples/native-cpp";

const EXAMPLES: &str = "../../../tests/Reeve.PluginNative.Tests/Examples";

fn main() -> std::io::Result<()> {
    println!("cargo::rerun-if-changed=c");
    println!("cargo::rerun-if-changed=../../../native/include/reeve.h");
    println!("cargo::rerun-if-changed={SAMPLE}");
    println!("cargo::rerun-if-changed={SAMPLE_CPP}");
    cc::Build::new()
        .include("../../../native/include")
        .include(format!("{SAMPLE}/vendor"))
        .files([format!("{SAMPLE}/plugin.c"), format!("{SAMPLE}/vendor/cJSON.c")])
        .define("_POSIX_C_SOURCE", "200809L")
        .define("main", "sample_main")
        .std("c11")
        .warnings_into_errors(true)
        .extra_warnings(true)
        .compile("sample");
    cc::Build::new()
        .cpp(true)
        .include("../../../native/include")
        .include(format!("{SAMPLE}/vendor"))
        .files([format!("{SAMPLE_CPP}/plugin.cpp"), String::from("c/sample_cpp.cpp")])
        .define("main", "plugin_main")
        .std("c++20")
        .warnings_into_errors(true)
        .extra_warnings(true)
        .compile("sample_cpp");
    cc::Build::new()
        .include("../../../native/include")
        .file("c/layout.c")
        .warnings_into_errors(true)
        .extra_warnings(true)
        .compile("suite");
    println!("cargo::rerun-if-changed={EXAMPLES}");
    let mut tests = String::new();
    for file in std::fs::read_dir(EXAMPLES)? {
        let path = std::fs::canonicalize(file?.path())?;
        let name = path.file_name().unwrap_or_default().to_string_lossy().into_owned();
        let record = name.split('.').next().unwrap_or_default();
        if record != "Empty" && record != "NativeError" {
            tests += &format!("({record}, {:?}),\n", path);
        }
    }
    let target = std::path::Path::new(&std::env::var("OUT_DIR").unwrap_or_default()).join("examples.rs");
    std::fs::write(target, format!("round_trips! {{ {tests} }}"))
}
