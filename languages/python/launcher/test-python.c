#include <stdio.h>
#include <stdlib.h>

int Py_BytesMain(int count, char **values);

int Py_BytesMain(int count, char **values) {
  for (int index = 1; index < count; index++) {
    printf("argument %s\n", values[index]);
  }
  const char *names[] = {"PYTHONHOME", "PYTHONPATH", "PYTHONDONTWRITEBYTECODE", "PYTHONUNBUFFERED"};
  for (size_t index = 0; index < sizeof names / sizeof *names; index++) {
    const char *value = getenv(names[index]);
    printf("%s %s\n", names[index], value == NULL ? "is not set" : value);
  }
  return 7;
}
