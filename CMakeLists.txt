cmake_minimum_required(VERSION 3.25)
project(TrainerNative VERSION 1.0.0 LANGUAGES CXX)

# Static runtime: players need no Visual C++ redistributable.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

add_library(trainer_native SHARED
    src/Native/Source/api.cpp
    src/Native/Source/gamemaker.cpp)
set_target_properties(trainer_native PROPERTIES OUTPUT_NAME "Trainer.Native" CXX_STANDARD 20 CXX_STANDARD_REQUIRED ON CXX_EXTENSIONS OFF)
target_include_directories(trainer_native PUBLIC src/Native/Include PRIVATE src/Native/Source)
target_compile_definitions(trainer_native PRIVATE TRAINER_NATIVE_EXPORTS)
if(MSVC)
    target_compile_options(trainer_native PRIVATE /W4 /WX /sdl /permissive- /utf-8 /guard:cf /EHsc)
    target_link_options(trainer_native PRIVATE /guard:cf /CETCOMPAT /Brepro)
endif()

include(CTest)
if(BUILD_TESTING)
    include(FetchContent)
    set(INSTALL_GTEST OFF CACHE BOOL "" FORCE)
    FetchContent_Declare(googletest
        URL https://github.com/google/googletest/archive/refs/tags/v1.17.0.zip
        URL_HASH SHA256=40d4ec942217dcc84a9ebe2a68584ada7d4a33a8ee958755763278ea1c5e18ff
        DOWNLOAD_EXTRACT_TIMESTAMP OFF)
    FetchContent_MakeAvailable(googletest)
    add_executable(native_tests tests/Native/native_tests.cpp src/Native/Source/gamemaker.cpp)
    set_target_properties(native_tests PROPERTIES CXX_STANDARD 20 CXX_STANDARD_REQUIRED ON CXX_EXTENSIONS OFF)
    target_include_directories(native_tests PRIVATE src/Native/Source)
    target_link_libraries(native_tests PRIVATE trainer_native GTest::gtest_main)
    if(MSVC)
        target_compile_options(native_tests PRIVATE /W4 /permissive- /utf-8 /EHsc)
    endif()
    add_test(NAME native_tests COMMAND native_tests)
endif()
