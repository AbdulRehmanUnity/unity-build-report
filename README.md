# Portable Build Report

An independent, editor-only Unity 6 package. No third-party packages, runtime code, scene setup, network access, or project-specific assets are required.

## Install in another project

Once the GitHub repository is public, open **Window > Package Management > Package Manager**, click **+ > Install package from Git URL**, and enter:

```text
https://github.com/AbdulRehmanUnity/unity-build-report.git
```

Git must be installed on your computer. The package is at the repository root, so no `?path=` option is needed. For a fixed release, append `#<tag>` after the maintainer publishes that tag.

In Unity, open **Window > Package Management > Package Manager**, click **+ > Install package from tarball**, and select `com.gamistan.build-report-1.0.0.tgz` (some versions label this **Add package from tarball**).

Alternatively, extract the source ZIP, then select **Install package from disk** and choose its `package.json`. Keep that folder available, or copy the `com.gamistan.build-report` folder into the project's `Packages` directory to embed it. Use only one installation method.

The original project can link to a shared external copy; no package source needs to live in its Assets or Packages folders.

## One shared copy for multiple projects

Extract the source ZIP into a permanent folder outside your Unity projects, for example `~/UnityTools/com.gamistan.build-report`. In each project, use **Install package from disk** and select that same `package.json`. Unity writes a local package reference into that project's package manifest; the source code stays in the shared folder. Updates to that folder are shared by projects that reference it. Other machines must install their own copy and adjust the reference.

This is an Editor extension, but Unity does not provide a supported app-wide installation mechanism for arbitrary UPM Editor tools. The global package cache is a download cache, not an autoload folder. Placing raw scripts in the Unity application does not make them part of UnityEditor.dll.

## Use

1. Open **Build Report > Open**.
2. Make a normal Unity Player build. Reports are captured automatically when available.
3. Click **Refresh** to load Unity's latest report, including an existing or failed build report if Unity generated one.
4. View summary, packed assets, output files, nested build steps, and messages. Search by path, extension, file role, severity, step or message text. The overview and Assets tab show every packed asset in one scrollable list. Asset/file lists can be filtered by type and sorted by size, name, type, or path in either direction. Ping locates source assets in the current project.
5. Select a saved report to revisit it. Export/import JSON to move reports between projects or machines.

The window does not initiate builds or modify build settings. Custom build scripts may opt into `BuildOptions.DetailedBuildReport`; no global build-handler override is installed. AssetBundle reports can be loaded with **Refresh** after your custom build runs.

## Storage and interpretation

- Keeps the 30 most recently saved report snapshots in `Library/PortableBuildReports`. Deleting Library removes local history. Export important reports first.
- Failed/cancelled builds are captured only if Unity writes a report. Early validation failures can produce no report. Check the timestamp and result when loading the latest report.
- Packed-asset bytes are aggregated per source path across packed files; repeated serialized content is counted. These are not compressed store/download sizes.
- Output size is Unity's build summary total. Exported Gradle/Xcode projects and platform packaging may have different final distribution sizes.
- Nested build-step durations overlap and should not be summed.
- Reports contain paths, project names and build messages. Export deliberately when sharing with others.
- JSON import supports this package's version 1 format, not arbitrary Unity `.buildreport` binary files.
- Editor code is excluded from player builds by the assembly definition.

## Compatibility and removal

Targets Unity 6 (6000.0+); compiled and smoke-tested against 6000.3.19f1. Other versions and build platforms require verification. Remove via Package Manager, or delete the embedded package folder if installed that way. Existing exports remain usable in another installation.

Unity API reference: https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Build.Reporting.BuildReport.html
