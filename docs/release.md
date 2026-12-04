# Release

Packages publish to GitHub Packages on merge to `main` via the org `dotnet-merge-publish` workflow. Versioning follows `build/version.json` (`2027.0.*`). Consumers PackageReference `2027.0.*` from nuget.org + GitHub Packages only.
