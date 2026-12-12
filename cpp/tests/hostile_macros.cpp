// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Proves that the headers survive the macros that Unreal Engine and the Windows, X11, C and POSIX headers define. The
// standard headers come first (as they would in a real build); then the macros are defined the way those platforms
// define them, or as undeclared identifiers so that any accidental expansion fails to compile; only then is
// lotfi.hpp included, so every token of the library is exposed to them.

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <limits>
#include <map>
#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "framework.hpp"

// Windows SDK (minwindef.h, windef.h, winnt.h, rpcndr.h, combaseapi.h, wingdi.h, winbase.h, winuser.h).
#define min(a, b) (((a) < (b)) ? (a) : (b))
#define max(a, b) (((a) > (b)) ? (a) : (b))
#define near
#define far
#define small char
#define hyper long long
#define interface struct
#define IN
#define OUT
#define OPTIONAL
#define CONST const
#define VOID void
#define TRUE 1
#define FALSE 0
#define ERROR 0
#define DELETE (0x00010000L)
#define IGNORE 0
#define INFINITE 0xFFFFFFFF
#define NO_ERROR 0L
#define CALLBACK
#define WINAPI
#define PASCAL
#define PURE = 0
#define THIS void
#define GetObject GetObjectW
#define GetMessage GetMessageW
#define SendMessage SendMessageW
#define CreateFile CreateFileW
#define LoadImage LoadImageW
#define DrawText DrawTextW
#define UpdateResource UpdateResourceW
#define DeleteFile DeleteFileW
#define CopyFile CopyFileW
#define GetClassName GetClassNameW
#define GetCurrentTime() GetTickCount()
#define ABSOLUTE 1
#define RELATIVE 2
#define OPAQUE 2
#define TRANSPARENT 1
#define Yield()
// winsock2.h / ws2def.h (#define PF_MAX AF_MAX), also an EPixelFormat enumerator in Unreal Engine.
#define PF_MAX lotfi_hostile_pf_max_expanded
// X11 (X.h, Xlib.h), pulled in by some Linux builds.
#define None 0L
#define Bool int
#define Status int
#define True 1
#define False 0
#define Success 0
#define Always 2
// C math (SVID; the Microsoft CRT's corecrt_math.h already defines these) and POSIX (sys/sysmacros.h).
#ifndef DOMAIN
#define DOMAIN 1
#endif
#ifndef OVERFLOW
#define OVERFLOW 3
#endif
#ifndef UNDERFLOW
#define UNDERFLOW 4
#endif
#define major(device) lotfi_hostile_major_expanded
#define minor(device) lotfi_hostile_minor_expanded
// Unreal Engine (AssertionMacros.h, UnrealMathUtility.h, Platform.h, LogMacros.h).
#define check(expr) lotfi_hostile_check_expanded
#define checkf(expr, ...) lotfi_hostile_checkf_expanded
#define checkSlow(expr) lotfi_hostile_checkslow_expanded
#define verify(expr) lotfi_hostile_verify_expanded
#define verifyf(expr, ...) lotfi_hostile_verifyf_expanded
#define ensure(expr) lotfi_hostile_ensure_expanded
#define ensureMsgf(expr, ...) lotfi_hostile_ensuremsgf_expanded
#define unimplemented() lotfi_hostile_unimplemented_expanded
#define TEXT(x) L##x
#define PI (3.1415926535897932f)
#define HALF_PI (1.57079632679f)
#define SMALL_NUMBER (1.e-8f)
#define KINDA_SMALL_NUMBER (1.e-4f)
#define BIG_NUMBER (3.4e+38f)
#define DELTA (0.00001f)
#define INDEX_NONE (-1)
#define FORCEINLINE inline
#define FORCENOINLINE
#define LIKELY(x) (x)
#define UNLIKELY(x) (x)
#define UE_LOG(...) lotfi_hostile_ue_log_expanded
#define DEPRECATED(...) lotfi_hostile_deprecated_expanded
#define UNUSED lotfi_hostile_unused_expanded
#define checkNoEntry() lotfi_hostile_checknoentry_expanded
#define checkCode(code) lotfi_hostile_checkcode_expanded
#define UE_PI (3.1415926535897932f)
#define UE_DOUBLE_PI (3.141592653589793238462643383279502884197169399)
#define UE_HALF_PI (1.57079632679f)
#define UE_SMALL_NUMBER (1.e-8f)
#define UE_KINDA_SMALL_NUMBER (1.e-4f)
#define UE_BIG_NUMBER (3.4e+38f)
#define UE_DELTA (0.00001f)
#define UE_ARRAY_COUNT(array) lotfi_hostile_array_count_expanded
// Unreal Engine's Templates/Casts.h redefines the keyword dynamic_cast (to UE4Casts_Private::DynamicCast, undeclared
// here), so the headers must not use it - nor RTTI at all, since Unreal modules build without it.
#if defined(__clang__)
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wkeyword-macro"
#endif
#define dynamic_cast UE4Casts_Private::DynamicCast
#if defined(__clang__)
#pragma clang diagnostic pop
#endif

#include <lotfi/lotfi.hpp>

LOTFI_TEST(hostile_macros_do_not_break_the_headers)
{
    const auto loaded = lotfi::read_fll("Engine: hostile\n"
                                        "InputVariable: distance\n range: 0 50\n term: near Trapezoid 0 0 5 15\n term: far Trapezoid 25 40 50 50\n"
                                        "OutputVariable: attack\n range: 0 1\n aggregation: Maximum\n defuzzifier: Centroid 200\n default: 0\n"
                                        " term: small Triangle 0 0.15 0.4\n term: interface Triangle 0.6 0.85 1\n"
                                        "RuleBlock: rules\n conjunction: Minimum\n disjunction: Maximum\n implication: Minimum\n activation: General\n"
                                        " rule: if distance is near then attack is interface\n rule: if distance is far then attack is small\n",
                                        {lotfi::integration::automatic()});
    LOTFI_EXPECT(loaded.has_value());
    if (!loaded)
    {
        return;
    }

    const lotfi::fuzzy_system& system = loaded.value();
    lotfi::workspace scratch = system.create_workspace();
    double in[1] = {3.0};
    double out[1] = {0.0};
    LOTFI_EXPECT(system.evaluate(in, 1, out, 1, scratch));
    LOTFI_EXPECT(out[0] > 0.6 && out[0] < 1.0);

    const auto explained = system.explain({3.0});
    LOTFI_EXPECT(explained.has_value() && explained->rules.size() == 2);
    LOTFI_EXPECT(system.aggregated_set({3.0}, 0).has_value());

    const auto set = lotfi::membership_function::triangle(0, 5, 10).value().to_piecewise_linear(0, 10, 1);
    LOTFI_EXPECT(set.has_value() && set.value().area() == 5.0);
    const auto smooth = lotfi::detail::adaptive_interpolation::interpolate(lotfi::membership_function::gaussian(5, 1.5).value(), 0, 10);
    LOTFI_EXPECT(smooth.has_value() && smooth.value().size() == 1001);
    LOTFI_EXPECT(lotfi::detail::scale_binary(5e-324, 1074) == 1.0);
    LOTFI_EXPECT(lotfi::parse_number("1.5e3") == 1500.0);
    LOTFI_EXPECT(lotfi::compute(lotfi::tnorm::minimum, 0.25, 0.5) == 0.25);
    LOTFI_EXPECT(!lotfi::read_fll("InputVariable: x\n").has_value());
}
