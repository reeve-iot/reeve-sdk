#include <dirent.h>
#include <dlfcn.h>
#include <limits.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include "reeve.h"

#define HOME_VARIABLE "REEVE_PYTHON_HOME"
#define LIBRARY_START "libpython3."
#define LIBRARY_END ".so.1.0"
#define PACKAGES "packages"
#define VERSION_PACKAGES PACKAGES "-cp3"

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

static bool find_entry(const char *directory, const char *start, const char *end, char *name) {
  DIR *entries = opendir(directory);
  if (entries == NULL) {
    fail("a directory the plugin needs cannot be read", directory);
  }
  bool found = false;
  for (struct dirent *entry = readdir(entries); entry != NULL && !found; entry = readdir(entries)) {
    size_t length = strlen(entry->d_name);
    if (length > strlen(start) + strlen(end) && strncmp(entry->d_name, start, strlen(start)) == 0 &&
        strcmp(entry->d_name + length - strlen(end), end) == 0) {
      strcpy(name, entry->d_name);
      found = true;
    }
  }
  closedir(entries);
  return found;
}

static void find_packages(const char *build, const char *minor, char *path, size_t size) {
  char any[NAME_MAX + 1], name[sizeof VERSION_PACKAGES + NAME_MAX], common[PATH_MAX], own[PATH_MAX];
  join(common, build, PACKAGES);
  if (!find_entry(build, VERSION_PACKAGES, "", any)) {
    snprintf(path, size, "%s", common);
    return;
  }
  snprintf(name, sizeof name, VERSION_PACKAGES "%s", minor);
  join(own, build, name);
  if (access(own, F_OK) != 0) {
    fprintf(stderr,
            "the plugin does not run on Python 3.%s, the Python of the pool: its build has packages for other versions "
            "and no %s; choose a version the plugin supports in the settings of the pool\n",
            minor, name);
    exit(1);
  }
  snprintf(path, size, "%s:%s", own, common);
}

int main(int count, char **values) {
  const char *home = getenv(HOME_VARIABLE);
  if (home == NULL) {
    fail(HOME_VARIABLE " is not set", "the plugin needs a Reeve that runs Python plugins and a manifest with \"python\"");
  }
  char build[PATH_MAX], script[PATH_MAX], directory[PATH_MAX], library[PATH_MAX];
  ssize_t length = readlink("/proc/self/exe", build, sizeof build - 1);
  if (length < 0) {
    fail("the directory of the plugin is unknown", "/proc/self/exe");
  }
  build[length] = 0;
  *strrchr(build, '/') = 0;
  join(script, build, "main.py");

  char name[NAME_MAX + 1];
  join(directory, home, "lib");
  if (!find_entry(directory, LIBRARY_START, LIBRARY_END, name)) {
    fail("the Python of the pool has no " LIBRARY_START "N" LIBRARY_END, directory);
  }
  join(library, directory, name);
  name[strlen(name) - strlen(LIBRARY_END)] = 0;
  char packages[2 * PATH_MAX];
  find_packages(build, name + strlen(LIBRARY_START), packages, sizeof packages);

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
  char *start[] = {values[0], "-s", script, NULL};
  return count > 1 ? run(count, values) : run(3, start);
}
