## What and why

<!-- What does this change, and why is it needed? Link the issue: Fixes #123 -->

## How it was verified

<!-- Tests added/changed, conformance suites run, reference values used. -->

## Checklist

- [ ] `dotnet build -c Release` passes with no warnings
- [ ] `dotnet test -c Release` passes (including `-p:LotfiTestNetStandard=true` if the library changed)
- [ ] Tests added or updated for the behaviour change
- [ ] Conformance goldens regenerated through the generator scripts, not edited by hand (if affected)
- [ ] Public API changes are reflected in `docs/design/SPEC.md` and have XML docs
- [ ] `CHANGELOG.md` updated under `Unreleased` (if user-visible)
- [ ] No new dependencies flow to library consumers; IL2CPP/AOT constraints respected
