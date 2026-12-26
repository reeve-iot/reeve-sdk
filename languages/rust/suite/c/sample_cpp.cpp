int plugin_main(int argc, char **argv);

extern "C" int sample_cpp_main(int argc, char **argv) {
  return plugin_main(argc, argv);
}
