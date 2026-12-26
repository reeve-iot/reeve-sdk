NATIVE := ../../native
VENDOR := ../native-c/vendor
PLATFORMS := linux-x64 linux-arm64
CXX_linux-x64 := x86_64-linux-gnu-g++
CXX_linux-arm64 := aarch64-linux-gnu-g++
STUBS := $(PLATFORMS:%=build/stub/%/libreeve.so.1)
CXXFLAGS := -std=c++20 -O2 -Wall -Wextra -Werror -I $(NATIVE)/include -I $(VENDOR)
LDFLAGS := -static-libstdc++ -static-libgcc -pthread

.PHONY: all clean

all: $(PLATFORMS:%=build/%/sample-native-cpp)

$(STUBS) &: $(NATIVE)/stub/reeve.c
	$(NATIVE)/build-stub.sh build/stub

build/%/sample-native-cpp: plugin.cpp $(VENDOR)/cJSON.c $(VENDOR)/cJSON.h $(NATIVE)/include/reeve.h build/stub/%/libreeve.so.1
	mkdir -p $(@D)
	$(CXX_$*) $(CXXFLAGS) -o $@ plugin.cpp $(VENDOR)/cJSON.c build/stub/$*/libreeve.so.1 $(LDFLAGS)

clean:
	rm -rf build
