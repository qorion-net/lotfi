// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// lotfi.hpp - umbrella header of the header-only C++17 runtime: read a FuzzyLite Language (.fll) model, compile it into
// an immutable fuzzy_system and evaluate it with the semantics of the C# reference implementation.
//
//     #include <lotfi/lotfi.hpp>
//
//     auto loaded = lotfi::read_fll(text);                  // lotfi::result<lotfi::fuzzy_system>
//     if (!loaded) { report(loaded.error().to_string()); }  // line, column and message; never throws
//     const lotfi::fuzzy_system& system = loaded.value();
//     lotfi::workspace scratch = system.create_workspace();  // one per thread
//     double in[] = {3.0, 8.0};
//     double out[1];
//     system.evaluate(in, 2, out, 1, scratch);               // allocation-free, thread-safe on a const system
//
// Tools that edit models read the text into a lotfi::model_document (document.hpp: read_document, write_fll) and edit
// and check it with editing.hpp (check_document, rename_variable, add_term, ...).
//
// Requirements: C++17 standard library only; works without exceptions and RTTI.
#ifndef LOTFI_LOTFI_HPP
#define LOTFI_LOTFI_HPP

/// Major version of the Lotfi C++ runtime.
#define LOTFI_VERSION_MAJOR 0
/// Minor version of the Lotfi C++ runtime.
#define LOTFI_VERSION_MINOR 1
/// Patch version of the Lotfi C++ runtime.
#define LOTFI_VERSION_PATCH 0

#include "core.hpp"
#include "document.hpp"
#include "editing.hpp"
#include "engine.hpp"
#include "fll.hpp"
#include "membership.hpp"
#include "piecewise_linear.hpp"
#include "rules.hpp"
#include "unicode.hpp"

#endif // LOTFI_LOTFI_HPP
