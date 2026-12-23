#include <stddef.h>

#include "reeve.h"

const size_t reeve_layout[] = {
    sizeof(reeve_plugin),
    offsetof(reeve_plugin, struct_size),
    offsetof(reeve_plugin, plugin_type_id),
    offsetof(reeve_plugin, operations),
    offsetof(reeve_plugin, facts_json),
    offsetof(reeve_plugin, user),
    offsetof(reeve_plugin, create),
    offsetof(reeve_plugin, start),
    offsetof(reeve_plugin, stop),
    offsetof(reeve_plugin, destroy),
    offsetof(reeve_plugin, call),
};

const int32_t reeve_numbers[] = {
    REEVE_ABI,
    REEVE_OK,
    REEVE_INVALID_ARGUMENT,
    REEVE_INVALID_JSON,
    REEVE_INVALID_STATE,
    REEVE_FAILED,
    REEVE_INTERNAL,
    REEVE_LOG_TRACE,
    REEVE_LOG_DEBUG,
    REEVE_LOG_INFO,
    REEVE_LOG_WARNING,
    REEVE_LOG_ERROR,
    REEVE_LOG_CRITICAL,
};
