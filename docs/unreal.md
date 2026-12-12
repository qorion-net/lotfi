# Unreal Engine and C++

Lotfi's runtime as header-only C++17, packaged as an Unreal Engine 5 plugin. The plugin's
[README](../unreal/README.md) has installation, the Blueprint walkthrough, a C++ example and the full behaviour notes.

**Status:** the C++ core is tested on GCC, Clang and MSVC. The plugin is tested with Unreal Engine 5.8.4 on Windows:
it builds without warnings, its automation tests and the golden files pass in the Editor, and a packaged Shipping
build gives the Editor's results bit for bit. Older engine versions are not supported.
Details: [plugin README](../unreal/README.md#compatibility).

## Two layers

- **C++ core** (`unreal/Lotfi/Source/Lotfi/Public/lotfi/*.hpp`): reads `.fll` text, compiles it into an immutable
  engine and evaluates it with the C# library's semantics: the same membership functions, operators, hedges, rule
  language, exact piecewise-linear pipeline (including the adaptive interpolant of `Integration.Auto`),
  FuzzyLite-compatible midpoint sampling, and `.fll` reader with the `# lotfi:` directives. No exceptions, no RTTI,
  standard library only, no Unreal dependency. No `.fis` reader and no Riemann/Trapezoid schemes.
- **Unreal wrappers**: the `ULotfiSystem` asset (`.fll` files import as *Lotfi Fuzzy System* assets), the
  `ULotfiBrainComponent` actor component for Blueprints, and the editor importer.

## Same numbers as C#

- `conformance/generators/Lotfi.GoldenGen` writes `golden/lotfi-*.json` from the C# library (exact, automatic and
  weighted modes). The C++ tests replay them at a relative tolerance of 10⁻¹², with the pyfuzzylite and
  `skfuzzy.control` suites, and exclude exactly the values the C# tests exclude through the shared
  [deviation list](conformance.md#deviations).
- The Unity sample's NPC brain is one of the pinned models, so `npc-brain.fll` gives the same decisions in .NET, Unity
  and the C++ core.
- The core requires precise floating point. Unreal builds game targets on Windows with `/fp:fast`, which breaks NaN
  handling, the maxima defuzzifiers and number parsing, so the plugin's `Lotfi` module requests
  `FPSemanticsMode.Precise`, a module that
  includes the core directly must do the same ([how](../unreal/README.md#installation)), and the headers refuse to
  compile under fast math.

## Usage

- **Unreal**: copy `unreal/Lotfi` into your project's `Plugins` folder, add `"Lotfi"` to your module's dependencies,
  drag a `.fll` file into the Content Browser and add a *Lotfi Brain* component to an actor. The
  [Blueprint walkthrough](../unreal/README.md#blueprint-walkthrough) drives an NPC with the NPC brain's inputs
  `health`, `distance` and `threat` and reads `aggression`.
- **Plain C++**: the CMake project in [`cpp/`](../cpp/CMakeLists.txt) exposes the headers as the INTERFACE target
  `lotfi::lotfi` and builds the tests. API and build commands: [The C++ core](../unreal/README.md#the-c-core).
