using System.IO.Compression;
using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxUpdaterTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static Uri ManifestUri(string url = "https://github.com/moideici/nemo-linux/releases/latest/download/manifest.json") =>
        new(url);

    private static string Manifest(string version = "0.2.0", string download = "nemo-linux.zip", long size = 42, string sha = Sha) =>
        $$"""{"version":"{{version}}","download":"{{download}}","sha256":"{{sha}}","size":{{size}},"notes":"Corrections"}""";

    [Fact]
    public void A_valid_manifest_resolves_its_relative_download()
    {
        var parsed = LinuxUpdater.ParseManifest(Manifest(), ManifestUri());

        Assert.NotNull(parsed);
        Assert.Equal("0.2.0", parsed!.Version);
        Assert.Equal(Sha, parsed.Sha256);
        Assert.Equal(42, parsed.Size);
        Assert.Equal(
            "https://github.com/moideici/nemo-linux/releases/latest/download/nemo-linux.zip",
            parsed.Download.ToString());
        Assert.Equal("Corrections", parsed.Notes);
    }

    [Fact]
    public void An_absolute_https_download_is_accepted()
    {
        var parsed = LinuxUpdater.ParseManifest(
            Manifest(download: "https://cdn.example.org/nemo/0.2.0.zip"),
            ManifestUri());

        Assert.NotNull(parsed);
        Assert.Equal("https://cdn.example.org/nemo/0.2.0.zip", parsed!.Download.ToString());
    }

    [Fact]
    public void A_loopback_http_download_is_accepted_for_local_releases()
    {
        var parsed = LinuxUpdater.ParseManifest(
            Manifest(download: "http://127.0.0.1:8080/nemo.zip"),
            ManifestUri("http://127.0.0.1:8080/manifest.json"));

        Assert.NotNull(parsed);
    }

    [Theory]
    [InlineData("0.2.0.0.0", "nemo.zip", 42, Sha)]
    [InlineData("0.2.0", "", 42, Sha)]
    [InlineData("0.2.0", "nemo.zip", 0, Sha)]
    [InlineData("0.2.0", "nemo.zip", 42, "pas-un-sha")]
    [InlineData("pas-une-version", "nemo.zip", 42, Sha)]
    public void An_invalid_manifest_is_refused(string version, string download, long size, string sha)
    {
        Assert.Null(LinuxUpdater.ParseManifest(Manifest(version, download, size, sha), ManifestUri()));
    }

    [Fact]
    public void An_http_download_outside_loopback_is_refused()
    {
        Assert.Null(LinuxUpdater.ParseManifest(
            Manifest(download: "http://example.org/nemo.zip"),
            ManifestUri()));
    }

    [Fact]
    public void An_oversized_package_is_refused()
    {
        Assert.Null(LinuxUpdater.ParseManifest(
            Manifest(size: LinuxUpdater.MaxBytes + 1),
            ManifestUri()));
    }

    [Fact]
    public void An_unreadable_manifest_is_refused()
    {
        Assert.Null(LinuxUpdater.ParseManifest("{", ManifestUri()));
        Assert.Null(LinuxUpdater.ParseManifest("[]", ManifestUri()));
        Assert.Null(LinuxUpdater.ParseManifest(null, ManifestUri()));
    }

    [Theory]
    [InlineData("0.1.0", "0.2.0", true)]
    [InlineData("0.2.0", "0.2.0", false)]
    [InlineData("0.3.0", "0.2.0", false)]
    [InlineData("0.1.9", "0.2.0", true)]
    [InlineData("", "0.2.0", true)]
    public void Only_a_newer_published_version_is_installed(string installed, string published, bool expected)
    {
        Assert.Equal(expected, LinuxUpdater.IsNewer(installed, published));
    }

    [Fact]
    public void A_script_install_lives_under_the_user_opt_directory()
    {
        var home = NewDirectory("nemo-home-");
        try
        {
            var install = Path.Combine(home, ".local", "opt", "nemo-linux");
            Directory.CreateDirectory(install);

            Assert.True(LinuxUpdater.IsScriptInstall(install, home));
            Assert.False(LinuxUpdater.IsScriptInstall(Path.Combine(home, "ailleurs"), home));
            Assert.False(LinuxUpdater.IsScriptInstall("/opt/nemo-linux", home));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [Fact]
    public void The_update_arguments_keep_paths_as_separate_values()
    {
        var arguments = LinuxUpdater.BuildUpdateArguments(
            "/tmp/nemo update/pkg",
            "/home/élève/.local/opt/nemo-linux",
            4242,
            "/home/élève/.config/nemo-linux/update-result.json",
            "0.2.0");

        Assert.Equal(
            [
                "--package", "/tmp/nemo update/pkg",
                "--install-dir", "/home/élève/.local/opt/nemo-linux",
                "--wait-pid", "4242",
                "--relaunch",
                "--result", "/home/élève/.config/nemo-linux/update-result.json",
                "--version", "0.2.0"
            ],
            arguments);
    }

    [Fact]
    public void Extracting_a_package_requires_the_app_and_the_update_script()
    {
        var root = NewDirectory("nemo-zip-");
        try
        {
            var zip = Path.Combine(root, "nemo.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                archive.CreateEntry("NemoLinux");
                archive.CreateEntry("scripts/update-linux.sh");
                archive.CreateEntry("NemoPc.Core.dll");
            }

            var package = LinuxUpdater.ExtractPackage(zip, Path.Combine(root, "pkg"));

            Assert.True(File.Exists(Path.Combine(package, "NemoLinux")));
            Assert.True(File.Exists(Path.Combine(package, "scripts", "update-linux.sh")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_zip_with_one_root_folder_is_accepted()
    {
        var root = NewDirectory("nemo-zip-nested-");
        try
        {
            var zip = Path.Combine(root, "nemo.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                archive.CreateEntry("nemo-linux/NemoLinux");
                archive.CreateEntry("nemo-linux/scripts/update-linux.sh");
            }

            var package = LinuxUpdater.ExtractPackage(zip, Path.Combine(root, "pkg"));

            Assert.EndsWith("nemo-linux", package, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(package, "NemoLinux")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void An_incomplete_zip_is_refused()
    {
        var root = NewDirectory("nemo-zip-incomplete-");
        try
        {
            var zip = Path.Combine(root, "nemo.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                archive.CreateEntry("NemoLinux");

            var error = Assert.Throws<NemoPc.Core.Api.UpdateFailedException>(
                () => LinuxUpdater.ExtractPackage(zip, Path.Combine(root, "pkg")));
            Assert.Contains("incomplet", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void The_self_check_accepts_a_complete_installation()
    {
        Assert.Equal(0, LinuxSelfCheck.Run());
    }

    private static string NewDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
