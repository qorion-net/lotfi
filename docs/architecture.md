# Architecture

The behavioural contract is the [design specification](design/SPEC.md); conventions are in
[CONTRIBUTING.md](../CONTRIBUTING.md).

## Project map

| Path | What | Built by |
|---|---|---|
| `src/Lotfi` | The library (`net10.0`, `net8.0`, `netstandard2.1`), the reference implementation | `Lotfi.slnx`, packed to NuGet |
| `tests/Lotfi.Tests` | Unit tests (xUnit v3): membership functions, operators, parser, exact algebra, engine, IO, threading, allocations, culture | `Lotfi.slnx` |
| `tests/Lotfi.Conformance.Tests` | Replays `conformance/golden/*.json`; brute-force validation of the exact mode | `Lotfi.slnx` |
| `conformance/` | Models, reference-tool generators (Python via `uv`, Octave via Docker, MATLAB with a licence), golden files, the deviation list, the generated report | generators run by hand |
| `conformance/generators/Lotfi.GoldenGen` | Writes the `lotfi-*` golden files (from the C# library), the `.fis` files Lotfi writes for MATLAB, and `REPORT.md` with the README summary tables | `Lotfi.slnx` |
| `benchmarks/Lotfi.Benchmarks` | BenchmarkDotNet suite, accuracy report, opt-in comparison | `Lotfi.slnx` |
| `samples/Tipper` | The quick start as a console program | `Lotfi.slnx`, run in CI |
| `samples/NpcBrain` | The Unity sample's simulation, headless, as a console program | `Lotfi.slnx` |
| `tools/Lotfi.DocGen` | Renders the figures in `docs/images` with the real library | `Lotfi.slnx` |
| `unity/net.qorion.lotfi` | The Unity package source (runtime, editor, sample) | `unity/build-package.ps1` |
| `unity/CompileCheck` | Compiles the package's C# as Unity would, against Unity reference assemblies | `Lotfi.slnx` |
| `unity/TestProject` | Unity 6000.3 project: the package's tests, golden replay and the sample in the Editor and in Mono/IL2CPP players | Unity, by hand |
| `unreal/Lotfi` | The Unreal plugin; the C++ core lives in `Source/Lotfi/Public/lotfi/` | Unreal Build Tool |
| `cpp/` | Standalone CMake project: the core as `lotfi::lotfi` plus its tests | CMake |
| `docs/` | This documentation; `docs/design/SPEC.md` is the specification | — |

## Inside the library

```text
FuzzySystemBuilder ──Build()──▶ SystemCompiler ──▶ FuzzySystem (immutable)
  Input/Output/term builders        validates, resolves rules,       Evaluate(span, span, workspace)
  Rules(text) → RuleParser          picks a pipeline per output      ├─ fuzzify the referenced terms
  Rule(RuleBuilder)                                                  ├─ antecedents (n-ary and/or nodes)
                                                                     └─ per output pipeline:
                                                                        ExactMamdaniPipeline   (PiecewiseLinear algebra)
                                                                        SampledMamdaniPipeline (Midpoint/Riemann/Trapezoid schemes)
                                                                        WeightedPipeline       (Sugeno, Tsukamoto)
```

| Part | Where | Role |
|---|---|---|
| Model | `Model/`, `Membership/`, `Operators/`, `Rules/` | The public, immutable description: variables, terms, membership functions, norms, hedges, rules as expression trees |
| Builders | `Builders/` | Mutable, validating front end; `Build()` copies the builder, so a builder can be reused |
| Engine | `Engine/` | `SystemCompiler` turns a definition into a `FuzzySystem` and picks the exact, sampled or weighted pipeline per output ([Defuzzification](defuzzification.md)); `FuzzyWorkspace` holds per-evaluation scratch; `WorkspacePool` serves the workspace-less overload |
| Exact algebra | `PiecewiseLinear.cs`, `Internal/Pwl.cs`, `Internal/PwlBuffer.cs`, `Internal/AdaptiveInterpolation.cs` | Clip/scale/Łukasiewicz transforms, envelope and sums with intersection points, closed-form area, centroid, bisector and maxima; interpolants of smooth output terms |
| IO | `IO/` | `.fll` and `.fis` readers and writers, the shared `# lotfi:` directives, invariant number handling |
| Diagnostics | `Explanation`, `Exceptions/`, `Internal/Suggestions.cs` | Traces, exception types, "did you mean" suggestions |

Constraints: no package dependencies; no reflection, `dynamic`, `Reflection.Emit` or default interface methods
(IL2CPP and AOT); no recursion proportional to the length of a rule; invariant culture for every number; the span path
must not allocate.

## C# and C++

C# is the reference; the C++ core in `unreal/Lotfi/Source/Lotfi/Public/lotfi/` is a port of SPEC sections 2.4 to 2.6
and the `.fll` reader of section 3, without exceptions or RTTI. Shared data, not shared code, keeps them together:

1. A behavioural change lands in C# first, with tests, and in the SPEC.
2. `dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- golden` regenerates the `lotfi-*`
   golden files from the C# library (deterministic output).
3. The C++ tests replay those files, the pyfuzzylite suites and the `skfuzzy.control` suites; the C++ side is ported
   until they pass at a relative tolerance of 10⁻¹².

The SPEC spells out what the port must reproduce bit for bit: crossing points, the adaptive interpolant's seeds and
refinement order, the summation orders of the sampled schemes.

## Build and test matrix

| What | Command | Where it runs |
|---|---|---|
| Build everything (.NET) | `dotnet build Lotfi.slnx -c Release` | CI: Ubuntu, Windows, macOS |
| Unit and conformance tests | `dotnet test tests/Lotfi.Tests -f net10.0` (and `net8.0`), the same for `tests/Lotfi.Conformance.Tests` | CI: Ubuntu, Windows, macOS |
| Tests against the `netstandard2.1` build | add `-p:LotfiTestNetStandard=true` | CI: Ubuntu, Windows, macOS |
| Quick-start sample | `dotnet run --project samples/Tipper` | CI |
| NuGet package | `dotnet pack src/Lotfi/Lotfi.csproj -c Release` | CI (Ubuntu), release |
| C++ core | `cmake -S cpp -B build && cmake --build build && ctest --test-dir build` | CI: GCC 14 and Clang 18 (C++17/20, libc++, ASan+UBSan), MSVC (C++17/20) |
| Unity compile check | `dotnet build unity/CompileCheck/Lotfi.Unity.CompileCheck.csproj` (`-p:UnityProfile=Player`) | CI |
| Unity package | `pwsh unity/build-package.ps1` | CI, release |
| Unity Editor tests and players | see [unity/TestProject](../unity/TestProject/README.md) | by hand (needs Unity) |
| Conformance report | `dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- report` | by hand |
| Figures | `dotnet run --project tools/Lotfi.DocGen` | by hand |
| Benchmarks | see [benchmarks/README.md](../benchmarks/README.md#how-to-run) | by hand |

- Pass a private `--artifacts-path` when several builds share a checkout; never create `bin/` or `obj/` in the
  repository.
- The release workflow (`.github/workflows/release.yml`, on a `v*` tag) builds, tests, packs, checks that the tag
  matches the package versions, takes the release notes from `CHANGELOG.md`, publishes to NuGet and GitHub Releases,
  and pushes the Unity package to the `upm` branch.
