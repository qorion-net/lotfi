// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi

#pragma once

// Include this header, not lotfi/lotfi.hpp directly, to use the C++ core (lotfi::fuzzy_system, lotfi::workspace, ...)
// from Unreal code. It wraps the core in THIRD_PARTY_INCLUDES_START/END and refuses to compile it with fast floating
// point math.
//
// Why: the core reproduces the .NET reference bit for bit and relies on IEEE semantics (NaN propagation, signed zeros,
// no reassociation). Unreal compiles game targets with MSVC /fp:fast by default on Windows (FPSemanticsMode.Default;
// editor targets too before BuildSettingsVersion.V7 of UE 5.8); built that way, the core's own test suite fails (NaN
// handling, mean of maxima, number parsing and hundreds of golden values). The Lotfi module sets FPSemantics = FPSemanticsMode.Precise in Lotfi.Build.cs; a module that includes this
// header must do the same, or this check stops the build. (Clang's -ffast-math is caught too; Unreal's Clang
// "Imprecise" mode cannot be detected here, so do not select it for such a module.)

#include "CoreMinimal.h"

#if (defined(_MSC_VER) && defined(_M_FP_FAST)) || defined(__FAST_MATH__)
#if !defined(LOTFI_ALLOW_FAST_MATH)
#error "Lotfi: the fuzzy-logic core needs precise floating point math. Add 'FPSemantics = FPSemanticsMode.Precise;' to this module's Build.cs (or define LOTFI_ALLOW_FAST_MATH to accept wrong results)."
#endif
#endif

THIRD_PARTY_INCLUDES_START
#include "lotfi/lotfi.hpp"
THIRD_PARTY_INCLUDES_END
