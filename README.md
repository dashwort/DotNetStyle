# DotNetStyle

DotNetStyle provides build-time readability checks for C# projects, including formatting, naming, control flow, method length and complexity.

## Use

Configure the [GitHub Packages NuGet feed](https://nuget.pkg.github.com/dashwort/index.json) and add the package as a development dependency, using an available version:

```xml
<PackageReference Include="DotNetStyle" Version="0.1.2" PrivateAssets="all" />
```

Run `dotnet build` to check your project. Project editor settings take precedence over the defaults.

## Develop

Use the SDK specified in `global.json`. Run `dotnet test -c Release` to run the tests. To check the packaged analyzer, run `dotnet pack src/DotNetStyle -c Release -o artifacts`, then `./scripts/test-package.ps1`.
