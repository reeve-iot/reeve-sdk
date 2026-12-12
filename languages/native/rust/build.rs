use std::env;

fn main() {
    println!("cargo:rerun-if-env-changed=REEVE_NATIVE_LIB_DIR");
    let dir = env::var("REEVE_NATIVE_LIB_DIR").unwrap_or_else(|_| {
        panic!(
            "REEVE_NATIVE_LIB_DIR is not set. Point it at the directory holding libreeve.so \
             (extract the libreeve release asset for your target, or run \
             `dotnet publish src/Reeve.Native -c Release -r linux-x64` in reeve-sdk)."
        )
    });
    println!("cargo:rustc-link-search=native={dir}");
    println!("cargo:rustc-link-lib=dylib=reeve");
    println!("cargo:rustc-link-arg-tests=-Wl,-rpath,{dir}");
}
