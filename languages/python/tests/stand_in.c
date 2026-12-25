#include <pthread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

#include "reeve.h"

#define FIELD "\x1f"
#define RECORD '\x1e'
#define MAX_FIELDS 4
#define MAX_NAMED 64

struct reeve_host {
  int given_up;
  int ended;
  char name[32];
};

struct reeve_reply {
  reeve_host *ends;
  char name[32];
};

typedef struct question {
  reeve_done done;
  void *state;
} question;

typedef struct order {
  char *text;
  char *fields[MAX_FIELDS];
} order;

typedef struct instance {
  void *made;
  reeve_host *host;
} instance;

static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;
static pthread_cond_t changed = PTHREAD_COND_INITIALIZER;
static const reeve_plugin *plugin;
static FILE *events;
static reeve_host hosts[MAX_NAMED];
static instance instances[MAX_NAMED];
static question questions[MAX_NAMED];
static int host_count, question_count;
static _Thread_local const char *last_error;

static void emit(const char *kind, const char *name, const char *first, const char *second, const char *third) {
  pthread_mutex_lock(&lock);
  fprintf(events, "%s" FIELD "%s" FIELD "%s" FIELD "%s" FIELD "%s%c", kind, name, first ? first : "",
          second ? second : "", third ? third : "", RECORD);
  fflush(events);
  pthread_mutex_unlock(&lock);
}

static int refuse(int status, const char *error) {
  last_error = error;
  return status;
}

static reeve_host *open_host(const char *name) {
  pthread_mutex_lock(&lock);
  reeve_host *host = &hosts[host_count++];
  pthread_mutex_unlock(&lock);
  snprintf(host->name, sizeof host->name, "%s", name);
  return host;
}

static reeve_host *find_host(const char *name) {
  for (int at = 0; at < host_count; at++) {
    if (strcmp(hosts[at].name, name) == 0) {
      return &hosts[at];
    }
  }
  abort();
}

static void change(int *what) {
  pthread_mutex_lock(&lock);
  *what = 1;
  pthread_cond_broadcast(&changed);
  pthread_mutex_unlock(&lock);
}

static reeve_reply *open_reply(const char *name, reeve_host *ends) {
  reeve_reply *reply = calloc(1, sizeof *reply);
  reply->ends = ends;
  snprintf(reply->name, sizeof reply->name, "%s", name);
  return reply;
}

static void answered(const char *kind, reeve_reply *reply, const char *first, const char *second, const char *third) {
  if (reply->ends != NULL) {
    change(&reply->ends->ended);
  }
  emit(kind, reply->name, first, second, third);
  free(reply);
}

static void *obey(void *argument) {
  order *given = argument;
  char *verb = given->fields[0], *name = given->fields[1], *third = given->fields[2], *fourth = given->fields[3];
  if (strcmp(verb, "create") == 0) {
    int at = atoi(name);
    instances[at].host = open_host(name);
    int status = plugin->create(plugin->user, instances[at].host, third, &instances[at].made);
    emit("created", name, status == REEVE_OK && instances[at].made != NULL ? "ok" : "failed", NULL, NULL);
  } else if (strcmp(verb, "start") == 0) {
    plugin->start(instances[atoi(name)].made, open_reply("start", NULL));
  } else if (strcmp(verb, "stop") == 0) {
    change(&instances[atoi(name)].host->given_up);
    plugin->stop(instances[atoi(name)].made, open_reply("stop", NULL));
  } else if (strcmp(verb, "destroy") == 0) {
    plugin->destroy(instances[atoi(name)].made);
    change(&instances[atoi(name)].host->ended);
  } else if (strcmp(verb, "give_up") == 0) {
    change(&find_host(name)->given_up);
  } else if (strcmp(verb, "answer") == 0) {
    questions[atoi(name)].done(questions[atoi(name)].state, REEVE_OK, third, NULL);
  } else if (strcmp(verb, "refuse") == 0) {
    questions[atoi(name)].done(questions[atoi(name)].state, REEVE_FAILED, NULL, third);
  } else {
    reeve_host *host = open_host(verb);
    reeve_reply *reply = open_reply(verb, strcmp(third, REEVE_OP_ALERT_SUBSCRIBE) == 0 ? NULL : host);
    plugin->call(plugin->user, *name ? instances[atoi(name)].made : NULL, host, third, fourth, reply);
  }
  emit("returned", verb, NULL, NULL, NULL);
  free(given->text);
  free(given);
  return NULL;
}

const char *reeve_sdk_version(void) {
  return "0.0.0";
}

int32_t reeve_run(const reeve_plugin *given, int argc, char **argv) {
  plugin = given;
  events = fdopen(atoi(getenv("STAND_IN_EVENTS")), "w");
  if (given->struct_size != sizeof *given || argc != 1 || argv[1] != NULL) {
    return refuse(REEVE_INVALID_ARGUMENT, "{\"code\":\"INVALID_ARGUMENT\",\"message\":\"The plugin is malformed.\"}");
  }
  for (const char *const *name = given->operations; *name != NULL; name++) {
    if (strcmp(*name, "unknown.operation") == 0) {
      fputs("Reeve does not know it.\n", stderr);
      return refuse(REEVE_INVALID_STATE, "{\"code\":\"INVALID_STATE\",\"message\":\"Reeve does not know it.\"}");
    }
    emit("answers", *name, NULL, NULL, NULL);
  }
  emit("runs", given->plugin_type_id, given->facts_json, NULL, NULL);
  char *line = NULL;
  size_t size = 0;
  while (getdelim(&line, &size, RECORD, stdin) > 0) {
    order *next = calloc(1, sizeof *next);
    line[strlen(line) - 1] = 0;
    char *rest = next->text = strdup(line);
    for (int at = 0; at < MAX_FIELDS; at++) {
      next->fields[at] = rest != NULL ? strsep(&rest, FIELD) : NULL;
    }
    pthread_t thread;
    pthread_create(&thread, NULL, obey, next);
    pthread_detach(thread);
  }
  free(line);
  return REEVE_OK;
}

int32_t reeve_call_async(reeve_host *host, const char *operation, const char *request_json, reeve_done done,
                         void *state) {
  if (host->ended) {
    return refuse(REEVE_INVALID_STATE, "{\"code\":\"INVALID_STATE\",\"message\":\"The reeve_host has ended.\"}");
  }
  pthread_mutex_lock(&lock);
  int at = question_count++;
  questions[at] = (question){.done = done, .state = state};
  pthread_mutex_unlock(&lock);
  char key[12];
  snprintf(key, sizeof key, "%d", at);
  emit("asked", key, host->name, operation, request_json);
  return REEVE_OK;
}

void reeve_reply_ok(reeve_reply *reply, const char *response_json) {
  answered("ok", reply, response_json, NULL, NULL);
}

void reeve_reply_fail(reeve_reply *reply, const char *code, const char *message, const char *details_json) {
  answered("fail", reply, code, message, details_json);
}

int32_t reeve_cancelled(reeve_host *host, int32_t wait_ms) {
  struct timespec until;
  clock_gettime(CLOCK_REALTIME, &until);
  until.tv_sec += wait_ms / 1000;
  until.tv_nsec += wait_ms % 1000 * 1000000L;
  if (until.tv_nsec >= 1000000000L) {
    until.tv_sec++;
    until.tv_nsec -= 1000000000L;
  }
  pthread_mutex_lock(&lock);
  int waited = 0;
  while (!host->given_up && !host->ended && waited == 0) {
    waited = pthread_cond_timedwait(&changed, &lock, &until);
  }
  int32_t result = host->ended ? REEVE_INVALID_STATE : host->given_up;
  pthread_mutex_unlock(&lock);
  return result;
}

void reeve_log(reeve_host *host, int32_t level, const char *message) {
  static const char *const levels[] = {
      [REEVE_LOG_TRACE] = "trace",     [REEVE_LOG_DEBUG] = "debug", [REEVE_LOG_INFO] = "info",
      [REEVE_LOG_WARNING] = "warning", [REEVE_LOG_ERROR] = "error", [REEVE_LOG_CRITICAL] = "critical",
  };
  emit("log", host->name, levels[level], message, NULL);
}

int32_t reeve_last_error(char **error_json) {
  *error_json = last_error != NULL ? strdup(last_error) : NULL;
  return REEVE_OK;
}

void reeve_free(char *text) {
  free(text);
}
