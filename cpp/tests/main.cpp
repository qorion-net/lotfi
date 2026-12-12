// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// Test runner: lotfi_tests [--conformance <folder>] [--filter <substring>]

#include <cstdio>
#include <cstring>
#include <string>

#if defined(_MSC_VER)
#include <crtdbg.h>
#include <cstdlib>
#endif

#include "framework.hpp"

#ifndef LOTFI_CONFORMANCE_DIR
#define LOTFI_CONFORMANCE_DIR "../conformance"
#endif

#if defined(_WIN32)
// SetErrorMode of kernel32 (declared here to keep <windows.h> and its macros out of the tests).
extern "C" __declspec(dllimport) unsigned int __stdcall SetErrorMode(unsigned int mode);
#endif

namespace
{
/// Unattended runs (CI, scripts) must fail with a message, never wait on a dialog: on Windows, crashes, aborts and
/// debug-CRT assertions are reported on stderr instead of in message boxes.
void report_crashes_without_dialogs()
{
#if defined(_WIN32)
    // SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX.
    SetErrorMode(0x8003U);
#endif
#if defined(_MSC_VER)
    _set_abort_behavior(0, _WRITE_ABORT_MSG | _CALL_REPORTFAULT);
#endif
#if defined(_MSC_VER) && defined(_DEBUG)
    _CrtSetReportMode(_CRT_ASSERT, _CRTDBG_MODE_FILE);
    _CrtSetReportFile(_CRT_ASSERT, _CRTDBG_FILE_STDERR);
    _CrtSetReportMode(_CRT_ERROR, _CRTDBG_MODE_FILE);
    _CrtSetReportFile(_CRT_ERROR, _CRTDBG_FILE_STDERR);
#endif
}
} // namespace

int main(int argc, char** argv)
{
    report_crashes_without_dialogs();
    lotfi_test::options().conformance_directory = LOTFI_CONFORMANCE_DIR;
    std::string filter;
    for (int i = 1; i < argc; ++i)
    {
        if (std::strcmp(argv[i], "--conformance") == 0 && i + 1 < argc)
        {
            lotfi_test::options().conformance_directory = argv[++i];
        }
        else if (std::strcmp(argv[i], "--filter") == 0 && i + 1 < argc)
        {
            filter = argv[++i];
        }
        else
        {
            std::fprintf(stderr, "usage: %s [--conformance <folder>] [--filter <substring>]\n", argv[0]);
            return 2;
        }
    }

    int run = 0;
    int failed = 0;
    for (const lotfi_test::test_case& test : lotfi_test::registry())
    {
        if (!filter.empty() && std::string(test.name).find(filter) == std::string::npos)
        {
            continue;
        }

        const int before = lotfi_test::failures();
        std::printf("[ RUN  ] %s\n", test.name);
        std::fflush(stdout);
        test.body();
        ++run;
        const bool passed = lotfi_test::failures() == before;
        failed += passed ? 0 : 1;
        std::printf("[ %s ] %s\n", passed ? " OK " : "FAIL", test.name);
        std::fflush(stdout);
    }

    std::printf("\n%d test(s) run, %d failed, %d check failure(s).\n", run, failed, lotfi_test::failures());
    return failed == 0 && run > 0 ? 0 : 1;
}
