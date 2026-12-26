#include <cstdio>
#include <cstdlib>
#include <exception>
#include <memory>
#include <mutex>
#include <stdexcept>
#include <string>
#include <string_view>
#include <utility>

#include "cJSON.h"
#include "reeve.h"

namespace {

constexpr const char *source_id = "lamp";

struct free_text {
  void operator()(char *text) const noexcept { reeve_free(text); }
};

struct free_json {
  void operator()(cJSON *value) const noexcept { cJSON_Delete(value); }
};

using reeve_text = std::unique_ptr<char, free_text>;
using json = std::unique_ptr<cJSON, free_json>;

class failure : public std::runtime_error {
 public:
  failure(std::string code, const std::string &message, std::string details = {})
      : std::runtime_error(message), code_(std::move(code)), details_(std::move(details)) {}

  void reply_to(reeve_reply *reply) const {
    reeve_reply_fail(reply, code_.c_str(), what(), details_.empty() ? nullptr : details_.c_str());
  }

 private:
  std::string code_;
  std::string details_;
};

std::string text_of(const cJSON *object, const char *member, std::string_view otherwise = {}) {
  const char *text = cJSON_GetStringValue(cJSON_GetObjectItem(object, member));
  return std::string(text == nullptr ? otherwise : text);
}

std::string print(const cJSON *value) {
  const std::unique_ptr<char, decltype(&cJSON_free)> text(cJSON_PrintUnformatted(value), &cJSON_free);
  return text == nullptr ? throw std::bad_alloc() : std::string(text.get());
}

json parse(const char *text) {
  json value(cJSON_Parse(text));
  return value == nullptr ? throw failure("INVALID_JSON", "The text is not JSON.") : std::move(value);
}

failure last_failure() {
  char *text = nullptr;
  reeve_last_error(&text);
  const reeve_text owned(text);
  const json error(cJSON_Parse(text == nullptr ? "{}" : text));
  const cJSON *details = cJSON_GetObjectItem(error.get(), "details");
  return failure(text_of(error.get(), "code", "FAILED"), text_of(error.get(), "message", "Reeve gave no reason."),
                 cJSON_IsObject(details) ? print(details) : std::string());
}

void tell(reeve_host *host, const char *operation, const json &request) {
  if (reeve_call(host, operation, print(request.get()).c_str(), nullptr) != REEVE_OK) {
    throw last_failure();
  }
}

template <typename Work>
void answer(reeve_reply *reply, Work work) noexcept {
  try {
    const json response = work();
    reeve_reply_ok(reply, response == nullptr ? nullptr : print(response.get()).c_str());
  } catch (const failure &error) {
    error.reply_to(reply);
  } catch (const std::exception &error) {
    reeve_reply_fail(reply, "FAILED", error.what(), nullptr);
  } catch (...) {
    reeve_reply_fail(reply, "FAILED", "The plugin failed for an unknown reason.", nullptr);
  }
}

class lamp {
 public:
  lamp(reeve_host *host, std::string name) : host_(host), name_(std::move(name)) {}

  void start() {
    report_all(host_);
    reeve_log(host_, REEVE_LOG_INFO, "The lamp is there.");
  }

  void report_all(reeve_host *host) {
    tell(host, REEVE_OP_DEVICE_DISCOVERED, description());
    const std::scoped_lock lock(mutex_);
    tell(host, REEVE_OP_DEVICE_STATE, state());
  }

  void take_command(reeve_host *host, const cJSON *request) {
    const bool on = wanted(cJSON_GetObjectItem(cJSON_GetObjectItem(request, "command"), "values"));
    const std::scoped_lock lock(mutex_);
    on_ = on;
    tell(host, REEVE_OP_DEVICE_STATE, state());
  }

 private:
  static bool wanted(const cJSON *values) {
    const cJSON *on = nullptr;
    const cJSON *value = nullptr;
    cJSON_ArrayForEach(value, values) {
      on = cJSON_GetObjectItem(value, "boolValue");
      if (text_of(value, "key") != "switch.channels[0].isOn" || !cJSON_IsBool(on)) {
        throw failure("NOT_SUPPORTED", "The lamp can only be switched on and off.");
      }
    }
    return on == nullptr ? throw failure("INVALID_ARGUMENT", "The command has no values.") : cJSON_IsTrue(on) != 0;
  }

  json description() const {
    json request(cJSON_CreateObject());
    cJSON *device = cJSON_AddObjectToObject(request.get(), "device");
    cJSON_AddStringToObject(device, "deviceKind", "switch");
    cJSON_AddStringToObject(device, "sourceId", source_id);
    cJSON_AddStringToObject(device, "friendlyName", name_.c_str());
    cJSON *channel = add_channel(device);
    cJSON_AddStringToObject(channel, "name", "Lamp");
    cJSON_AddStringToObject(channel, "stateKey", "power");
    cJSON_AddBoolToObject(channel, "isControllable", true);
    return request;
  }

  json state() const {
    json request(cJSON_CreateObject());
    cJSON_AddStringToObject(request.get(), "sourceId", source_id);
    cJSON *device = cJSON_AddObjectToObject(request.get(), "state");
    cJSON_AddStringToObject(device, "type", "Switch");
    cJSON_AddStringToObject(device, "sourceId", source_id);
    cJSON_AddStringToObject(device, "friendlyName", name_.c_str());
    cJSON_AddBoolToObject(device, "online", true);
    cJSON_AddBoolToObject(add_channel(device), "isOn", on_);
    return request;
  }

  static cJSON *add_channel(cJSON *device) {
    cJSON *channel = cJSON_CreateObject();
    cJSON_AddItemToArray(cJSON_AddArrayToObject(device, "channels"), channel);
    cJSON_AddNumberToObject(channel, "index", 0);
    return channel;
  }

  reeve_host *host_;
  std::string name_;
  std::mutex mutex_;
  bool on_ = false;
};

json run_kelvin_block(const cJSON *request) {
  const cJSON *mired = cJSON_GetObjectItem(cJSON_GetObjectItem(request, "inputs"), "Mired");
  if (!cJSON_IsNumber(mired) || mired->valuedouble <= 0) {
    throw failure("FAILED", "The input Mired is not a positive number.",
                  R"({"kind":"Coded","workflowCode":"NOT_A_COLOR_TEMPERATURE"})");
  }
  json response(cJSON_CreateObject());
  cJSON_AddNumberToObject(cJSON_AddObjectToObject(response.get(), "outputs"), "Kelvin", 1000000 / mired->valuedouble);
  return response;
}

extern "C" {

static int32_t create(void *, reeve_host *host, const char *config_json, void **instance) {
  try {
    *instance = new lamp(host, text_of(parse(config_json).get(), "name", "Lamp"));
    return REEVE_OK;
  } catch (...) {
    return REEVE_FAILED;
  }
}

static void start(void *instance, reeve_reply *reply) {
  answer(reply, [&]() -> json {
    static_cast<lamp *>(instance)->start();
    return nullptr;
  });
}

static void stop(void *, reeve_reply *reply) {
  reeve_reply_ok(reply, nullptr);
}

static void destroy(void *instance) {
  delete static_cast<lamp *>(instance);
}

static void call(void *, void *instance, reeve_host *host, const char *operation, const char *request_json,
                 reeve_reply *reply) {
  answer(reply, [&]() -> json {
    const std::string_view name(operation);
    const json request = parse(request_json);
    if (name == REEVE_OP_BLOCK_EXECUTE) {
      return run_kelvin_block(request.get());
    }
    if (name == REEVE_OP_INPUT_COMMAND) {
      static_cast<lamp *>(instance)->take_command(host, request.get());
    } else if (name == REEVE_OP_INPUT_RESYNC) {
      static_cast<lamp *>(instance)->report_all(host);
    } else {
      throw failure("NOT_SUPPORTED", operation);
    }
    return nullptr;
  });
}

}

}

int main(int argc, char **argv) {
  static constexpr const char *operations[] = {REEVE_OP_INPUT_COMMAND, REEVE_OP_INPUT_RESYNC, REEVE_OP_BLOCK_EXECUTE,
                                               nullptr};
  const reeve_plugin plugin{
      .struct_size = sizeof(reeve_plugin),
      .plugin_type_id = "sample-native-cpp",
      .operations = operations,
      .facts_json = nullptr,
      .user = nullptr,
      .create = create,
      .start = start,
      .stop = stop,
      .destroy = destroy,
      .call = call,
  };
  if (reeve_run(&plugin, argc, argv) == REEVE_OK) {
    return EXIT_SUCCESS;
  }
  std::fprintf(stderr, "%s\n", last_failure().what());
  return EXIT_FAILURE;
}
