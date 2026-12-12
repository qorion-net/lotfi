<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-wordmark-dark.svg">
    <img alt="Lotfi" src="assets/logo-wordmark-light.svg" height="56">
  </picture>
</p>

<p align="center">Dokładna logika rozmyta dla .NET, Unity i Unreal Engine.</p>

<p align="center">
  <a href="https://github.com/qorion-net/lotfi/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/qorion-net/lotfi/actions/workflows/ci.yml/badge.svg"></a>
  <a href="https://www.nuget.org/packages/Lotfi"><img alt="NuGet" src="https://img.shields.io/nuget/v/Lotfi.svg"></a>
  <a href="LICENSE"><img alt="Licencja: MIT" src="https://img.shields.io/github/license/qorion-net/lotfi.svg"></a>
</p>

<p align="center"><a href="README.md">English</a> · Polski</p>

Lotfi to biblioteka wnioskowania rozmytego (Mamdani, Sugeno, Tsukamoto) bez zależności. Fuzzy Logic Toolbox MATLAB-a,
FuzzyLite i scikit-fuzzy defuzyfikują, próbkując zbiór wyjściowy na siatce; Lotfi całkuje go **analitycznie** (środek
ciężkości, bisektor i maksima), więc wynik nie ma błędu dyskretyzacji i nie ma rozdzielczości do strojenia.

## Instalacja

```sh
dotnet add package Lotfi
```

Platformy docelowe: `net10.0`, `net8.0` i `netstandard2.1` (Unity). Biblioteka to czysty kod zarządzany, a jej port
C++ korzysta wyłącznie z biblioteki standardowej. Nie ma w niej nic zależnego od platformy, więc powinna działać
wszędzie tam, gdzie .NET, Unity i Unreal Engine; sekcja [Weryfikacja](#weryfikacja) podaje, co przetestowano.

## Użycie

```csharp
using Lotfi;

var tipper = FuzzySystem.Mamdani()
    .Input("service", 0, 10, v => v
        .Gaussian("poor", center: 0, sigma: 1.5)
        .Gaussian("good", center: 5, sigma: 1.5)
        .Gaussian("excellent", center: 10, sigma: 1.5))
    .Input("food", 0, 10, v => v
        .Trapezoid("rancid", 0, 0, 1, 3)
        .Trapezoid("delicious", 7, 9, 10, 10))
    .Output("tip", 0, 30, v => v
        .Triangle("cheap", 0, 5, 10)
        .Triangle("average", 10, 15, 20)
        .Triangle("generous", 20, 25, 30))
    .Rules("""
        if service is poor or food is rancid then tip is cheap
        if service is good then tip is average
        if service is excellent or food is delicious then tip is generous
        """)
    .Build();

double tip = tipper.Evaluate(("service", 3.0), ("food", 8.0))["tip"];   // 18.0059
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/inference-dark.svg">
  <img alt="Trzy panele dla service 3 i food 8. a: wejścia przecinają swoje termy na poziomach 0,135, 0,411 i 0,500. b: trzy termy wyjściowe przycięte na tych poziomach. c: zbiór zagregowany ze środkiem ciężkości w 18,006." src="docs/images/inference-light.svg">
</picture>

Co liczy to wywołanie: **a** wejścia są rozmywane, **b** każda reguła przycina swój term wyjściowy, **c** środek
ciężkości połączonego zbioru to napiwek.

## Dokładna defuzyfikacja

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/exact-vs-sampled-dark.svg">
  <img alt="Dwa panele. a: zagregowany zbiór wyjściowy z 10 dokładnymi punktami załamania, 12 próbkami w punktach środkowych i dwoma środkami ciężkości, 18,006 (dokładny) i 17,850 (punkty środkowe). b: największy błąd środka ciężkości w funkcji liczby próbek dla próbkowania w punktach środkowych, Riemanna i trapezowego, malejący od około 1 przy 8 próbkach do około 5e-6 przy 4096." src="docs/images/exact-vs-sampled-light.svg">
</picture>

**a** Powyższy zbiór wyjściowy ma 10 punktów załamania. Lotfi całkuje go wzorem zamkniętym (18,006); 12 próbek
w punktach środkowych daje 17,850. **b** Błąd próbkowania maleje wraz z rozdzielczością, ale nigdy nie spada do zera;
wynik dokładny nie ma go wcale.

- Dokładna dla kawałkami liniowych termów wyjściowych (trójkąty, trapezy, rampy, prostokąty, punkty dyskretne). Termy
  gładkie, takie jak gaussowskie, są przybliżane interpolantem adaptacyjnym z dokładnością do 3,8·10⁻⁶ wysokości termu.
- To także najszybsza ze zmierzonych opcji: dziesiątki punktów załamania zamiast setek próbek.
- Gdy liczą się identyczne liczby, dostępne są schematy próbkowania odtwarzające FuzzyLite, scikit-fuzzy i MATLAB.

Szczegóły: [Defuzzification](docs/defuzzification.md).

## Możliwości

| | |
|---|---|
| Wnioskowanie | Mamdani, Takagi–Sugeno (stałe i liniowe), Tsukamoto |
| Elementy | [18 funkcji przynależności](docs/membership-functions.md), 7 T-norm, 9 S-norm, modyfikatory (hedges); wszystkie rozszerzalne |
| Język reguł | `and` / `or` / nawiasy, modyfikatory, wagi, nazwy w Unicode; albo typowane API bez napisów |
| Defuzyfikatory | Środek ciężkości, bisektor, średnie / najmniejsze / największe z maksimów, średnia i suma ważona |
| Pliki | Odczyt i zapis FuzzyLite `.fll` i MATLAB `.fis` |
| Wykonanie | Niezmienne, bezpieczne wątkowo systemy; API na spanach bez alokacji |
| Silniki | Pakiet Unity i plugin Unreal Engine, każdy z wizualnym edytorem modeli |

```csharp
FuzzySystem.Load("model.fis").Save("model.fll");            // convert between formats

Span<double> outputs = stackalloc double[1];
tipper.Evaluate([3.0, 8.0], outputs);                       // no allocations

Console.WriteLine(tipper.Explain(("service", 3.0), ("food", 8.0)));   // every degree and rule activation
```

Błędy w regułach są zgłaszane wraz z pozycją:

```text
Rule 2, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?
    if service is excelent then tip is generous
                  ^^^^^^^^
```

## Weryfikacja

Wartości referencyjne powstały przez uruchomienie każdego z narzędzi; Lotfi odtwarza je odpowiadającym schematem
próbkowania:

<!-- conformance-summary-readme:begin (source: conformance/REPORT.md) -->
| Narzędzie referencyjne | Porównane wartości | Maks. różnica |
|---|---:|---:|
| pyfuzzylite 8.0.6 (FuzzyLite) | 35 281 | 7.5e-13 |
| scikit-fuzzy 0.5.0 | 3 730 | 4.2e-13 |
| MATLAB R2026b Update 1, Fuzzy Logic Toolbox 26.2 | 19 904 | 6.8e-13 |
| Octave fuzzy-logic-toolkit 0.6.2 | 4 827 | 1.4e-14 |
<!-- conformance-summary-readme:end -->

- 68 zestawów z MATLAB-a obejmuje pliki `.fis` zapisane przez `writeFIS` MATLAB-a oraz pliki zapisane przez Lotfi,
  które `readfis` MATLAB-a wczytuje bez ostrzeżeń. Toolkit dla GNU Octave jest punktem odniesienia, który każdy może
  uruchomić bez licencji.
- Tryb dokładny zgadza się z niezależnym całkowaniem siłowym (2 000 000 próbek) dla 18 859 wartości, w granicach
  błędu samej metody siłowej (największa różnica 3.8e-8).
- 22 udokumentowane [odstępstwa](conformance/deviations.json) (błędy narzędzi i celowe różnice, 449 wartości) są wykluczone
  z porównania i policzone w [raporcie](conformance/REPORT.md).
- 1072 testy jednostkowe i 415 testów zgodności działają na .NET 10, .NET 8 i kompilacji `netstandard2.1`. Port C++
  odtwarza te pliki referencyjne, które potrafi wczytać (81 ze 182 zestawów; nie ma czytnika `.fis`), na GCC, Clangu
  i MSVC.
- Testy .NET przechodzą na Windowsie x64, Linuksie x64, Linuksie ARM64 i macOS ARM64; testy C++ na Windowsie x64,
  Linuksie x64 i Linuksie ARM64 (emulowanym).

## Wydajność

<!-- benchmarks-headline:begin (source: benchmarks/README.md) -->
| Jedna ewaluacja | Czas | Alokacje |
|---|---:|---:|
| Mamdani, 2 wejścia, 3 reguły, dokładny środek ciężkości | 432 ns | 0 B |
| Mamdani, 2 wejścia, 49 reguł, dokładny środek ciężkości | 637 ns | 0 B |
| Sugeno, 2 wejścia, 3 reguły | 46 ns | 0 B |
<!-- benchmarks-headline:end -->

Ryzen 9 7900X, .NET 10. Metoda, pełne tabele i porównanie z innymi bibliotekami .NET:
[benchmarki](benchmarks/README.md).

## Unity i Unreal Engine

**Unity.** Pakiet `net.qorion.lotfi` importuje pliki `.fll` / `.fis` jako assety, oblicza je komponentem `FuzzyBrain`,
rysuje model w inspektorach i pozwala go edytować w Model Editorze. Mono i IL2CPP.
[Przewodnik](unity/net.qorion.lotfi/README.md).

**Unreal Engine.** Plugin zawiera port C++17 w postaci samych nagłówków (tylko biblioteka standardowa), który czyta
te same pliki `.fll` i zwraca te same liczby, oraz Model Editor dla zasobów modeli.
[Przewodnik](unreal/README.md).

Przetestowane w Unity 6.3 LTS (edytor, buildy Mono i IL2CPP) oraz w Unreal Engine 5.8.4 (edytor i spakowany build
Shipping) na Windowsie: każdy build odtwarza wartości referencyjne, a buildy zgadzają się z edytorami co do bitu.
To są wspierane wersje silników; starsze nie są wspierane. Pozostałe platformy powinny działać, ale nie były
uruchamiane.

Zaimportowany plik jest liczony tak, jak policzyłoby go jego własne narzędzie: `.fll` z FuzzyLite zachowuje
próbkowanie FuzzyLite, chyba że plik albo ustawienie importu wskazuje całkowanie dokładne. Modele utworzone
w edytorach modeli są dokładne.

## Dokumentacja

Strony dokumentacji są po angielsku:

[Getting started](docs/getting-started.md) ·
[Concepts](docs/concepts.md) ·
[Membership functions](docs/membership-functions.md) ·
[Rule language](docs/rule-language.md) ·
[Inference](docs/inference.md) ·
[Defuzzification](docs/defuzzification.md) ·
[File formats](docs/file-formats.md) ·
[Performance](docs/performance.md) ·
[Diagnostics](docs/diagnostics.md) ·
[Conformance](docs/conformance.md) ·
[Architecture](docs/architecture.md) ·
[Contributing](CONTRIBUTING.md)

## Licencja

[MIT](LICENSE). Nazwa na cześć Lotfiego A. Zadeha, który w 1965 roku wprowadził zbiory rozmyte.

Lotfi jest projektem niezależnym, niepowiązanym z właścicielami narzędzi, z którymi współpracuje, ani przez nich
niewspieranym. MATLAB jest zastrzeżonym znakiem towarowym The MathWorks, Inc.; Unity jest znakiem towarowym Unity
Technologies; Unreal Engine jest znakiem towarowym Epic Games, Inc.; FuzzyLite jest znakiem towarowym FuzzyLite
Limited.
