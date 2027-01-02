# Build and verify VeyloraRx

To try the portable version, follow [Get the preview](../README.md#get-the-preview).

Use the .NET 11 SDK and Windows Native AOT build tools, including MSVC x64 and the Windows SDK. Run from the repository root.

```text
dotnet build VeyloraRx.slnx -c Release
dotnet run tools/Verify.cs -- --publish-only
```

Run the full desktop checks only on an isolated Windows runner. The [Windows verification workflow](../.github/workflows/verify.yml) runs `dotnet run tools/Verify.cs -- --package` and exercises taskbar takeover and recovery.

For co-development, point `VeyloraRxReactiveDBProject` at a trusted local `ReactiveDB.csproj`. You can set it in the environment for one build. To use a sibling checkout on this computer, create the following untracked `VeyloraRx.ReactiveDB.props.user` at the repository root. The environment setting takes precedence.

```xml
<Project>
  <PropertyGroup>
    <VeyloraRxReactiveDBProject>$(MSBuildThisFileDirectory)..\ReactiveDB\src\ReactiveDB\ReactiveDB.csproj</VeyloraRxReactiveDBProject>
  </PropertyGroup>
</Project>
```

With neither setting, MSBuild restores ReactiveDB `0.1.0-alpha.2` from NuGet. See the [package verification notes](Verification.md#reactivedb-010-alpha2) for the release checks and the separate history of the earlier alpha.1 detection.

The publish check writes separate `VeyloraRx.exe` and `VeyloraRxCtl.exe` outputs under `artifacts/publish` and rejects sidecar DLLs. The test check uses TUnit and Microsoft Testing Platform, writes Cobertura reports under `artifacts/coverage` and fails on incomplete coverage. See the [verification notes](Verification.md) for test environments and prior results.

## Portable ZIP

Successful **Windows verification** pull request runs retain the unsigned `VeyloraRx-win-x64.zip` for seven days. Review the proposed merge and follow the [isolated alpha test and recovery guide](Alpha-Testing.md) before running it. The ZIP contains both Native AOT executables, documentation and branding.

Pass the two output folders printed by the publish check to [Package.cs](../tools/Package.cs), desktop first. Replace the example folder names with the actual paths.

```text
dotnet run tools/Package.cs -- "artifacts/publish/VeyloraRx/desktop-build-id" "artifacts/publish/VeyloraRxCtl/client-build-id"
```

The command verifies the two native x64 executable headers, rejects DLLs and checks every archive entry against its input before replacing `artifacts/VeyloraRx-win-x64.zip`. It prints a SHA-256 digest for comparison. The preview is unsigned. Extract it into its own folder. Before switching versions, quit VeyloraRx and confirm that Windows controls are visible. Run the new copy with `--safe` first.
