#include <dirent.h>
#include <dlfcn.h>
#include <limits.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include "reeve.h"

#define HOME_VARIABLE "REEVE_PYTHON_HOME"
#define LIBRARY_START "libpython3."
#define LIBRARY_END ".so.1.0"

__attribute__((used)) static const char *(*const host_library)(void) = reeve_sdk_version;

static void fail(const char *text, const char *detail) {
  fprintf(stderr, "%s: %s\n", text, detail);
  exit(1);
}

static void join(char *into, const char *directory, const char *name) {
  if (snprintf(into, PATH_MAX, "%s/%s", directory, name) >= PATH_MAX) {
    fail("a path is too long", directory);
  }
}

static void find_library(const char *home, char *path) {
  char directory[PATH_MAX];
  join(directory, home, "lib");
  DIR *entries = opendir(directory);
  if (entries == NULL) {
    fail("the Python of the pool cannot be read", directory);
  }
  for (struct dirent *entry = readdir(entries); entry != NULL; entry = readdir(entries)) {
    size_t length = strlen(entry->d_name);
    if (length > strlen(LIBRARY_END) && strncmp(entry->d_name, LIBRARY_START, strlen(LIBRARY_START)) == 0 &&
        strcmp(entry->d_name + length - strlen(LIBRARY_END), LIBRARY_END) == 0) {
      join(path, directory, entry->d_name);
      closedir(entries);
      return;
    }
  }
  fail("the Python of the pool has no " LIBRARY_START "*" LIBRARY_END, directory);
}

int main(int count, char **values) {
  (void)count;
  const char *home = getenv(HOME_VARIABLE);
  if (home == NULL) {
    fail(HOME_VARIABLE " is not set", "the plugin needs a Reeve that runs Python plugins and a reeve-python.json in its build");
  }
  char build[PATH_MAX], library[PATH_MAX], packages[PATH_MAX], script[PATH_MAX];
  ssize_t length = readlink("/proc/self/exe", build, sizeof build - 1);
  if (length < 0) {
    fail("the directory of the plugin is unknown", "/proc/self/exe");
  }
  build[length] = 0;
  *strrchr(build, '/') = 0;
  join(packages, build, "packages");
  join(script, build, "main.py");
  find_library(home, library);

  void *python = dlopen(library, RTLD_NOW | RTLD_GLOBAL);
  if (python == NULL) {
    fail("the Python of the pool cannot be loaded", dlerror());
  }
  int (*run)(int, char **) = (int (*)(int, char **))dlsym(python, "Py_BytesMain");
  if (run == NULL) {
    fail("the Python of the pool cannot be started", dlerror());
  }
  setenv("PYTHONHOME", home, 1);
  setenv("PYTHONPATH", packages, 1);
  setenv("PYTHONDONTWRITEBYTECODE", "1", 1);
  setenv("PYTHONUNBUFFERED", "1", 1);
  char *arguments[] = {values[0], "-s", script, NULL};
  return run(3, arguments);
}
