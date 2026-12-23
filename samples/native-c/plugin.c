#include <pthread.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "cJSON.h"
#include "reeve.h"

#define SOURCE_ID "lamp"

typedef struct {
  reeve_host *host;
  char *name;
  pthread_mutex_t lock;
  bool on;
} lamp;

static void answer(reeve_reply *reply, cJSON *response) {
  char *text = cJSON_PrintUnformatted(response);
  reeve_reply_ok(reply, text);
  cJSON_free(text);
  cJSON_Delete(response);
}

static void pass_on_failure(reeve_reply *reply) {
  char *text = NULL;
  reeve_last_error(&text);
  cJSON *error = cJSON_Parse(text == NULL ? "{}" : text);
  const char *code = cJSON_GetStringValue(cJSON_GetObjectItem(error, "code"));
  const char *message = cJSON_GetStringValue(cJSON_GetObjectItem(error, "message"));
  reeve_reply_fail(reply, code, message, NULL);
  cJSON_Delete(error);
  reeve_free(text);
}

static bool ask(reeve_host *host, const char *operation, cJSON *request) {
  char *text = cJSON_PrintUnformatted(request);
  int32_t status = reeve_call(host, operation, text, NULL);
  cJSON_free(text);
  cJSON_Delete(request);
  return status == REEVE_OK;
}

static cJSON *describe(const lamp *self) {
  cJSON *device = cJSON_CreateObject();
  cJSON_AddStringToObject(device, "deviceKind", "switch");
  cJSON_AddStringToObject(device, "sourceId", SOURCE_ID);
  cJSON_AddStringToObject(device, "friendlyName", self->name);
  cJSON *channel = cJSON_CreateObject();
  cJSON_AddNumberToObject(channel, "index", 0);
  cJSON_AddStringToObject(channel, "name", "Lamp");
  cJSON_AddStringToObject(channel, "stateKey", "power");
  cJSON_AddBoolToObject(channel, "isControllable", true);
  cJSON_AddItemToArray(cJSON_AddArrayToObject(device, "channels"), channel);
  cJSON *request = cJSON_CreateObject();
  cJSON_AddItemToObject(request, "device", device);
  return request;
}

static cJSON *state(const lamp *self) {
  cJSON *channel = cJSON_CreateObject();
  cJSON_AddNumberToObject(channel, "index", 0);
  cJSON_AddBoolToObject(channel, "isOn", self->on);
  cJSON *device = cJSON_CreateObject();
  cJSON_AddStringToObject(device, "type", "Switch");
  cJSON_AddStringToObject(device, "sourceId", SOURCE_ID);
  cJSON_AddStringToObject(device, "friendlyName", self->name);
  cJSON_AddBoolToObject(device, "online", true);
  cJSON_AddItemToArray(cJSON_AddArrayToObject(device, "channels"), channel);
  cJSON *request = cJSON_CreateObject();
  cJSON_AddStringToObject(request, "sourceId", SOURCE_ID);
  cJSON_AddItemToObject(request, "state", device);
  return request;
}

static bool report_all(lamp *self, reeve_host *host) {
  if (!ask(host, REEVE_OP_DEVICE_DISCOVERED, describe(self))) {
    return false;
  }
  pthread_mutex_lock(&self->lock);
  bool reported = ask(host, REEVE_OP_DEVICE_STATE, state(self));
  pthread_mutex_unlock(&self->lock);
  return reported;
}

static bool switch_and_report(lamp *self, reeve_host *host, bool on) {
  pthread_mutex_lock(&self->lock);
  self->on = on;
  bool reported = ask(host, REEVE_OP_DEVICE_STATE, state(self));
  pthread_mutex_unlock(&self->lock);
  return reported;
}

static int32_t create(void *user, reeve_host *host, const char *config_json, void **instance) {
  (void)user;
  cJSON *config = cJSON_Parse(config_json);
  const char *name = cJSON_GetStringValue(cJSON_GetObjectItem(config, "name"));
  char *own_name = strdup(name == NULL ? "Lamp" : name);
  cJSON_Delete(config);
  lamp *self = calloc(1, sizeof *self);
  if (own_name == NULL || self == NULL) {
    free(own_name);
    free(self);
    return REEVE_FAILED;
  }
  self->host = host;
  self->name = own_name;
  pthread_mutex_init(&self->lock, NULL);
  *instance = self;
  return REEVE_OK;
}

static void start(void *instance, reeve_reply *reply) {
  lamp *self = instance;
  if (!report_all(self, self->host)) {
    pass_on_failure(reply);
    return;
  }
  reeve_log(self->host, REEVE_LOG_INFO, "The lamp is there.");
  reeve_reply_ok(reply, NULL);
}

static void stop(void *instance, reeve_reply *reply) {
  (void)instance;
  reeve_reply_ok(reply, NULL);
}

static void destroy(void *instance) {
  lamp *self = instance;
  pthread_mutex_destroy(&self->lock);
  free(self->name);
  free(self);
}

static void take_command(lamp *self, reeve_host *host, const cJSON *request, reeve_reply *reply) {
  const cJSON *wanted = NULL;
  const cJSON *value = NULL;
  cJSON_ArrayForEach(value, cJSON_GetObjectItem(cJSON_GetObjectItem(request, "command"), "values")) {
    const char *key = cJSON_GetStringValue(cJSON_GetObjectItem(value, "key"));
    const cJSON *on = cJSON_GetObjectItem(value, "boolValue");
    if (key == NULL || strcmp(key, "switch.channels[0].isOn") != 0 || !cJSON_IsBool(on)) {
      reeve_reply_fail(reply, "NOT_SUPPORTED", "The lamp can only be switched on and off.", NULL);
      return;
    }
    wanted = on;
  }
  if (wanted == NULL) {
    reeve_reply_fail(reply, "INVALID_ARGUMENT", "The command has no values.", NULL);
  } else if (switch_and_report(self, host, cJSON_IsTrue(wanted))) {
    reeve_reply_ok(reply, NULL);
  } else {
    pass_on_failure(reply);
  }
}

static void run_kelvin_block(const cJSON *request, reeve_reply *reply) {
  const cJSON *mired = cJSON_GetObjectItem(cJSON_GetObjectItem(request, "inputs"), "Mired");
  if (!cJSON_IsNumber(mired) || mired->valuedouble <= 0) {
    reeve_reply_fail(reply, "FAILED", "The input Mired is not a positive number.",
                     "{\"kind\":\"Coded\",\"workflowCode\":\"NOT_A_COLOR_TEMPERATURE\"}");
    return;
  }
  cJSON *response = cJSON_CreateObject();
  cJSON_AddNumberToObject(cJSON_AddObjectToObject(response, "outputs"), "Kelvin", 1000000 / mired->valuedouble);
  answer(reply, response);
}

static void call(void *user, void *instance, reeve_host *host, const char *operation, const char *request_json,
                 reeve_reply *reply) {
  (void)user;
  cJSON *request = cJSON_Parse(request_json);
  if (strcmp(operation, REEVE_OP_INPUT_COMMAND) == 0) {
    take_command(instance, host, request, reply);
  } else if (strcmp(operation, REEVE_OP_BLOCK_EXECUTE) == 0) {
    run_kelvin_block(request, reply);
  } else if (report_all(instance, host)) {
    reeve_reply_ok(reply, NULL);
  } else {
    pass_on_failure(reply);
  }
  cJSON_Delete(request);
}

int main(int argc, char **argv) {
  static const char *const operations[] = {REEVE_OP_INPUT_COMMAND, REEVE_OP_INPUT_RESYNC, REEVE_OP_BLOCK_EXECUTE, NULL};
  const reeve_plugin plugin = {
      .struct_size = sizeof plugin,
      .plugin_type_id = "sample-native-c",
      .operations = operations,
      .create = create,
      .start = start,
      .stop = stop,
      .destroy = destroy,
      .call = call,
  };
  if (reeve_run(&plugin, argc, argv) == REEVE_OK) {
    return EXIT_SUCCESS;
  }
  char *error = NULL;
  reeve_last_error(&error);
  fprintf(stderr, "%s\n", error == NULL ? "reeve_run failed" : error);
  reeve_free(error);
  return EXIT_FAILURE;
}
