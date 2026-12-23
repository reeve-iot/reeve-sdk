#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "reeve.h"

typedef struct thermometer {
  reeve_host *host;
} thermometer;

static int32_t create(void *user, reeve_host *host, const char *config_json, void **instance) {
  (void)user;
  (void)config_json;
  thermometer *self = (thermometer *)malloc(sizeof(thermometer));
  if (self == NULL) {
    return REEVE_FAILED;
  }

  self->host = host;
  *instance = self;
  return REEVE_OK;
}

static void destroy(void *instance) {
  free(instance);
}

static int read_temperature(double *celsius) {
  long millidegrees;
  FILE *file = fopen("/sys/class/thermal/thermal_zone0/temp", "r");
  if (file == NULL) {
    return 0;
  }

  int found = fscanf(file, "%ld", &millidegrees) == 1;
  fclose(file);
  if (found) {
    *celsius = (double)millidegrees / 1000.0;
  }

  return found;
}

static int32_t report(reeve_host *host) {
  int32_t status = reeve_call(host, REEVE_OP_DEVICE_DISCOVERED,
                              "{\"device\":{\"deviceKind\":\"sensor\",\"sourceId\":\"cpu\",\"friendlyName\":\"Processor\","
                              "\"temperature\":{\"stateKey\":\"temperature\",\"displayName\":\"Temperature\","
                              "\"isControllable\":false,\"unit\":\"°C\"}}}",
                              NULL);
  if (status != REEVE_OK) {
    return status;
  }

  double celsius;
  if (!read_temperature(&celsius)) {
    return reeve_call(host, REEVE_OP_DEVICE_AVAILABILITY, "{\"sourceId\":\"cpu\",\"online\":false}", NULL);
  }

  char state[256];
  snprintf(state, sizeof state,
           "{\"sourceId\":\"cpu\",\"state\":{\"type\":\"Sensor\",\"sourceId\":\"cpu\",\"friendlyName\":\"Processor\","
           "\"online\":true,\"temperature\":%.1f}}",
           celsius);
  return reeve_call(host, REEVE_OP_DEVICE_STATE, state, NULL);
}

static void report_and_reply(reeve_host *host, reeve_reply *reply) {
  if (report(host) == REEVE_OK) {
    reeve_reply_ok(reply, NULL);
    return;
  }

  char *error = NULL;
  reeve_last_error(&error);
  reeve_reply_fail(reply, "FAILED", "The temperature was not reported.", error);
  reeve_free(error);
}

static void start(void *instance, reeve_reply *reply) {
  report_and_reply(((thermometer *)instance)->host, reply);
}

static void stop(void *instance, reeve_reply *reply) {
  (void)instance;
  reeve_reply_ok(reply, NULL);
}

static void call(void *user, void *instance, reeve_host *host, const char *operation, const char *request_json,
                 reeve_reply *reply) {
  (void)user;
  (void)instance;
  (void)request_json;
  if (strcmp(operation, REEVE_OP_HEALTH_GET) == 0) {
    reeve_reply_ok(reply, "{\"status\":\"Healthy\"}");
  } else if (strcmp(operation, REEVE_OP_INPUT_RESYNC) == 0) {
    report_and_reply(host, reply);
  } else {
    reeve_reply_fail(reply, "NOT_SUPPORTED", operation, NULL);
  }
}

int main(int argc, char **argv) {
  static const char *const operations[] = {REEVE_OP_HEALTH_GET, REEVE_OP_INPUT_RESYNC, NULL};
  reeve_plugin plugin;
  memset(&plugin, 0, sizeof plugin);
  plugin.struct_size = sizeof plugin;
  plugin.plugin_type_id = "acme-thermometer";
  plugin.operations = operations;
  plugin.create = create;
  plugin.start = start;
  plugin.stop = stop;
  plugin.destroy = destroy;
  plugin.call = call;
  return reeve_run(&plugin, argc, argv) == REEVE_OK ? EXIT_SUCCESS : EXIT_FAILURE;
}
