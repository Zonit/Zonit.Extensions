; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
ZONITUS0001 | Zonit.Extensions.Auth | Error | A [UserSetting] property has no public getter or no public set accessor (init does not count).
ZONITUS0002 | Zonit.Extensions.Auth | Error | A user setting key has characters other than lowercase letters, digits, '.', '-' and '_', or is longer than 200.
ZONITUS0003 | Zonit.Extensions.Auth | Error | Two types, or two properties of one class, use the same user setting key.
ZONITUS0004 | Zonit.Extensions.Auth | Warning | A user setting's type has no generated JSON metadata, so it fails under Native AOT or trimming.
ZONITUS0005 | Zonit.Extensions.Auth | Error | A [UserSetting] property gives a key although its type is an IUserSetting with a key of its own.
ZONITUS0006 | Zonit.Extensions.Auth | Error | [UserSetting] is on a component, or on a class without a public parameterless constructor.
