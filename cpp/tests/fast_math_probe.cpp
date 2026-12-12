// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Compiled with fast math (MSVC /fp:fast, GCC and Clang -ffast-math) by the CTest lotfi_fast_math_is_refused, which
// passes only when the build stops with the headers' "Lotfi needs precise floating-point math" error. Never part of
// the default build.

#include <lotfi/lotfi.hpp>

int main()
{
    return lotfi::read_fll("").has_value() ? 1 : 0;
}
