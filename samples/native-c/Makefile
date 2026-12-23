NATIVE := ../../native
PLATFORMS := linux-x64 linux-arm64
CC_linux-x64 := x86_64-linux-gnu-gcc
CC_linux-arm64 := aarch64-linux-gnu-gcc
STUBS := $(PLATFORMS:%=build/stub/%/libreeve.so.1)
CFLAGS := -std=c11 -D_POSIX_C_SOURCE=200809L -O2 -Wall -Wextra -Werror -I $(NATIVE)/include -I vendor

.PHONY: all clean

all: $(PLATFORMS:%=build/%/sample-native-c)

$(STUBS) &: $(NATIVE)/stub/reeve.c
	$(NATIVE)/build-stub.sh build/stub

build/%/sample-native-c: plugin.c vendor/cJSON.c vendor/cJSON.h $(NATIVE)/include/reeve.h build/stub/%/libreeve.so.1
	mkdir -p $(@D)
	$(CC_$*) $(CFLAGS) -o $@ plugin.c vendor/cJSON.c build/stub/$*/libreeve.so.1 -pthread

clean:
	rm -rf build
