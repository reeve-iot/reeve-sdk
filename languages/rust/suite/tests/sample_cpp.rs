//! The sample in C++, driven by the same harness as a plugin in Rust.

mod sample;

use std::ffi::{c_char, c_int};

use suite as _;

const PLUGIN: &str = "sample-native-cpp";

unsafe extern "C" {
    #[link_name = "sample_cpp_main"]
    fn plugin_main(argc: c_int, argv: *mut *mut c_char) -> c_int;
}
