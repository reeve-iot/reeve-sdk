#include <stddef.h>
#include <stdio.h>

#include "reeve.h"

#define MEMBER(name) printf(#name " %zu %zu\n", offsetof(reeve_plugin, name), sizeof(((reeve_plugin *)0)->name))

int main(void) {
  MEMBER(struct_size);
  MEMBER(plugin_type_id);
  MEMBER(operations);
  MEMBER(facts_json);
  MEMBER(user);
  MEMBER(create);
  MEMBER(start);
  MEMBER(stop);
  MEMBER(destroy);
  MEMBER(call);
  printf("reeve_plugin 0 %zu\n", sizeof(reeve_plugin));
  return 0;
}
