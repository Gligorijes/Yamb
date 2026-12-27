# Third-party notices

Yamb is licensed under the GNU General Public License v3.0 or later
(`GPL-3.0-or-later`). See `LICENSE` for the full license text.

The project uses the following third-party components. Full license texts are
available from the linked upstream projects and in the corresponding NuGet
packages.

## Runtime components

| Component | License | Project |
| --- | --- | --- |
| .NET 10 runtime and Windows Desktop (WPF) | MIT | https://github.com/dotnet/runtime |
| Microsoft.Data.Sqlite | MIT | https://github.com/dotnet/efcore |
| Microsoft.EntityFrameworkCore and related EF Core packages | MIT | https://github.com/dotnet/efcore |
| Microsoft.Extensions.* packages | MIT | https://github.com/dotnet/runtime |
| SQLitePCLRaw.* packages | Apache-2.0 | https://github.com/ericsink/SQLitePCL.raw |
| SQLite | Public domain | https://www.sqlite.org/copyright.html |

## Test and development-only components

These are not part of the distributed game binaries:

| Component | License | Project |
| --- | --- | --- |
| xunit and xunit.runner.visualstudio | Apache-2.0 | https://github.com/xunit/xunit |
| Microsoft.NET.Test.Sdk | MIT | https://github.com/microsoft/vstest |
| coverlet.collector | MIT | https://github.com/coverlet-coverage/coverlet |
| FluentAssertions 6.x | Apache-2.0 | https://github.com/fluentassertions/fluentassertions |
| Stryker.NET (CI mutation testing) | Apache-2.0 | https://github.com/stryker-mutator/stryker-net |

## Fonts

The Windows UI uses system fonts installed with Windows (`Segoe UI`,
`Segoe UI Variable`, `Segoe UI Symbol`, `Segoe MDL2 Assets` and `Consolas`).
No Microsoft font files are bundled or redistributed by this project.

## Audio

All game sound cues are synthesized at runtime by `SoundSynth` in
`src/Yamb.Presentation.Wpf/GameSounds.cs`; no third-party audio files are
included.

## Future components

If Steamworks integration or other third-party assets are added later, their
license notices must be added to this file before distribution.
