# DotNetStyle

Add one development dependency to a C# project or Directory.Build.props.

    <PackageReference Include="DotNetStyle" Version="0.1.0" PrivateAssets="all" />

Replace the version with a published GitHub Packages version. Use the .NET 10 SDK.
Run dotnet build to check formatting, naming, control flow, method length,
complexity and warning suppression. Project editor settings take precedence over defaults.

## Build and release

Use the .NET SDK in global.json and a full checkout. Open a pull request against main.
The required verify job builds and tests the solution. Nerdbank.GitVersioning
calculates the release version from version.json and Git history on main.

Run dotnet test -c Release, then dotnet pack src/DotNetStyle -c Release -o artifacts and ./scripts/test-package.ps1.
Configure the GitHub Packages feed at https://nuget.pkg.github.com/dashwort/index.json with read:packages.
Use a NuGet.Config package source mapping for DotNetStyle to select this feed.
