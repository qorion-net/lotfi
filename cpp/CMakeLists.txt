# Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
#
# Standalone build of the header-only C++17 runtime. The headers live in the Unreal plugin
# (unreal/Lotfi/Source/Lotfi/Public/lotfi) - the single source of truth; this project only exposes them as the
# INTERFACE target lotfi::lotfi and builds the tests that replay ../conformance/golden.
#
#   cmake -S cpp -B build -DCMAKE_BUILD_TYPE=Release
#   cmake --build build
#   ctest --test-dir build --output-on-failure
#
# Use from another CMake project with add_subdirectory(<repo>/cpp) or, after `cmake --install`, find_package(lotfi).

cmake_minimum_required(VERSION 3.16)
project(lotfi_cpp VERSION 0.1.0 DESCRIPTION "Lotfi header-only C++17 fuzzy logic runtime" LANGUAGES CXX)

set(LOTFI_INCLUDE_DIR "${CMAKE_CURRENT_SOURCE_DIR}/../unreal/Lotfi/Source/Lotfi/Public")
get_filename_component(LOTFI_INCLUDE_DIR "${LOTFI_INCLUDE_DIR}" ABSOLUTE)

add_library(lotfi INTERFACE)
add_library(lotfi::lotfi ALIAS lotfi)
target_include_directories(lotfi INTERFACE "$<BUILD_INTERFACE:${LOTFI_INCLUDE_DIR}>" "$<INSTALL_INTERFACE:include>")
target_compile_features(lotfi INTERFACE cxx_std_17)

# Results match the C# reference bit for bit only without fused multiply-adds, which GCC and Clang form by default
# (on ARM64 in particular). MSVC does not contract under its default /fp:precise.
option(LOTFI_STRICT_FP "Compile targets that use lotfi::lotfi with -ffp-contract=off (GCC, Clang)" ON)
if(LOTFI_STRICT_FP)
    target_compile_options(lotfi INTERFACE "$<$<CXX_COMPILER_ID:GNU,Clang,AppleClang>:-ffp-contract=off>")
endif()

if(CMAKE_CURRENT_SOURCE_DIR STREQUAL CMAKE_SOURCE_DIR)
    set(LOTFI_TOP_LEVEL ON)
else()
    set(LOTFI_TOP_LEVEL OFF)
endif()

option(LOTFI_BUILD_TESTS "Build the Lotfi C++ tests" ${LOTFI_TOP_LEVEL})
option(LOTFI_INSTALL "Generate the install target" ${LOTFI_TOP_LEVEL})
option(LOTFI_NO_EXCEPTIONS "Build the tests without exceptions and RTTI, as Unreal Engine modules are built" ON)
option(LOTFI_WARNINGS_AS_ERRORS "Treat compiler warnings as errors in the tests" ON)
option(LOTFI_SANITIZE "Build the tests with AddressSanitizer and UndefinedBehaviorSanitizer (GCC, Clang)" OFF)
set(LOTFI_CXX_STANDARD 17 CACHE STRING "C++ standard for the tests (17 or 20; Unreal Engine 5.3+ compiles modules as C++20)")

if(LOTFI_INSTALL)
    include(GNUInstallDirs)
    include(CMakePackageConfigHelpers)
    install(DIRECTORY "${LOTFI_INCLUDE_DIR}/lotfi" DESTINATION "${CMAKE_INSTALL_INCLUDEDIR}")
    install(TARGETS lotfi EXPORT lotfiTargets)
    install(EXPORT lotfiTargets NAMESPACE lotfi:: DESTINATION "${CMAKE_INSTALL_LIBDIR}/cmake/lotfi" FILE lotfiConfig.cmake)
    write_basic_package_version_file("${CMAKE_CURRENT_BINARY_DIR}/lotfiConfigVersion.cmake" COMPATIBILITY SameMinorVersion ARCH_INDEPENDENT)
    install(FILES "${CMAKE_CURRENT_BINARY_DIR}/lotfiConfigVersion.cmake" DESTINATION "${CMAKE_INSTALL_LIBDIR}/cmake/lotfi")
endif()

if(NOT LOTFI_BUILD_TESTS)
    return()
endif()

enable_testing()
find_package(Threads REQUIRED)

add_executable(lotfi_tests
    tests/main.cpp
    tests/numeric_tests.cpp
    tests/piecewise_linear_tests.cpp
    tests/membership_tests.cpp
    tests/fll_tests.cpp
    tests/document_tests.cpp
    tests/editing_tests.cpp
    tests/engine_tests.cpp
    tests/regression_tests.cpp
    tests/conformance_tests.cpp
    tests/hostile_macros.cpp)
target_link_libraries(lotfi_tests PRIVATE lotfi::lotfi Threads::Threads)
target_compile_definitions(lotfi_tests PRIVATE "LOTFI_CONFORMANCE_DIR=\"${CMAKE_CURRENT_SOURCE_DIR}/../conformance\"")
set_target_properties(lotfi_tests PROPERTIES CXX_STANDARD ${LOTFI_CXX_STANDARD} CXX_STANDARD_REQUIRED ON CXX_EXTENSIONS OFF)

if(MSVC)
    # /fp:precise is MSVC's default, stated explicitly: the headers refuse /fp:fast (see core.hpp).
    target_compile_options(lotfi_tests PRIVATE /W4 /permissive- /fp:precise /utf-8 /Zc:__cplusplus /bigobj)
    if(LOTFI_WARNINGS_AS_ERRORS)
        target_compile_options(lotfi_tests PRIVATE /WX)
    endif()
    if(LOTFI_NO_EXCEPTIONS)
        string(REPLACE "/EHsc" "" CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS}")
        string(REPLACE "/GR" "" CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS}")
        # C4577 ('noexcept' used with no exception handling mode) fires for every noexcept function, the standard
        # library's included, once exceptions are off; Unreal's toolchain disables it the same way.
        target_compile_options(lotfi_tests PRIVATE /EHs-c- /GR- /wd4577)
        target_compile_definitions(lotfi_tests PRIVATE _HAS_EXCEPTIONS=0)
    endif()
else()
    target_compile_options(lotfi_tests PRIVATE
        -Wall -Wextra -Wpedantic -Wshadow -Wconversion -Wsign-conversion -Wundef -Wold-style-cast -Wcast-qual
        -Wnon-virtual-dtor -Wimplicit-fallthrough -Wmissing-declarations -Wdouble-promotion
        # Bit-for-bit reproducible arithmetic: no fused multiply-add contraction.
        -ffp-contract=off)
    if(LOTFI_WARNINGS_AS_ERRORS)
        target_compile_options(lotfi_tests PRIVATE -Werror)
    endif()
    if(LOTFI_NO_EXCEPTIONS)
        target_compile_options(lotfi_tests PRIVATE -fno-exceptions -fno-rtti)
    endif()
    if(LOTFI_SANITIZE)
        target_compile_options(lotfi_tests PRIVATE -fsanitize=address,undefined -fno-sanitize-recover=all -fno-omit-frame-pointer)
        target_link_options(lotfi_tests PRIVATE -fsanitize=address,undefined)
    endif()
endif()

add_test(NAME lotfi_tests COMMAND lotfi_tests --conformance "${CMAKE_CURRENT_SOURCE_DIR}/../conformance")

# The headers refuse fast math with an #error: this test builds a probe with it and passes only on that error.
add_executable(lotfi_fast_math_probe EXCLUDE_FROM_ALL tests/fast_math_probe.cpp)
target_link_libraries(lotfi_fast_math_probe PRIVATE lotfi::lotfi)
set_target_properties(lotfi_fast_math_probe PROPERTIES CXX_STANDARD ${LOTFI_CXX_STANDARD} CXX_STANDARD_REQUIRED ON CXX_EXTENSIONS OFF)
if(MSVC)
    target_compile_options(lotfi_fast_math_probe PRIVATE /fp:fast)
else()
    target_compile_options(lotfi_fast_math_probe PRIVATE -ffast-math)
endif()
add_test(NAME lotfi_fast_math_is_refused
         COMMAND "${CMAKE_COMMAND}" --build "${CMAKE_BINARY_DIR}" --target lotfi_fast_math_probe --config "$<IF:$<BOOL:$<CONFIG>>,$<CONFIG>,Release>")
set_tests_properties(lotfi_fast_math_is_refused PROPERTIES PASS_REGULAR_EXPRESSION "Lotfi needs precise floating-point math")
