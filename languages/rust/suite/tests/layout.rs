//! The bindings and the header describe the same interface.

use std::mem::offset_of;

use ::reeve_plugin::Level;
use ::reeve_plugin::sys::*;
use suite as _;

unsafe extern "C" {
    static reeve_layout: [usize; 11];
    static reeve_numbers: [i32; 13];
}

#[test]
fn the_structure_has_the_layout_of_the_header() {
    let layout = [
        size_of::<reeve_plugin>(),
        offset_of!(reeve_plugin, struct_size),
        offset_of!(reeve_plugin, plugin_type_id),
        offset_of!(reeve_plugin, operations),
        offset_of!(reeve_plugin, facts_json),
        offset_of!(reeve_plugin, user),
        offset_of!(reeve_plugin, create),
        offset_of!(reeve_plugin, start),
        offset_of!(reeve_plugin, stop),
        offset_of!(reeve_plugin, destroy),
        offset_of!(reeve_plugin, call),
    ];
    assert_eq!(layout, unsafe { reeve_layout });
}

#[test]
fn the_numbers_are_those_of_the_header() {
    let numbers = [
        REEVE_ABI as i32,
        REEVE_OK,
        REEVE_INVALID_ARGUMENT,
        REEVE_INVALID_JSON,
        REEVE_INVALID_STATE,
        REEVE_FAILED,
        REEVE_INTERNAL,
        Level::Trace as i32,
        Level::Debug as i32,
        Level::Info as i32,
        Level::Warning as i32,
        Level::Error as i32,
        Level::Critical as i32,
    ];
    assert_eq!(numbers, unsafe { reeve_numbers });
}
