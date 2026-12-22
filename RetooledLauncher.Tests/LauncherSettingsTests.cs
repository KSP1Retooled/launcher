using KSP.Retooled.Launcher.Releases;
using KSP.Retooled.Launcher.Settings;
using KSP.Retooled.Launcher.Utils;
using Xunit;

namespace KSP.Retooled.Launcher.Tests;

public sealed class LauncherSettingsTests : IDisposable
{
    private readonly string file = Path.Combine(Path.GetTempPath(), "retooled-settings-" + Guid.NewGuid().ToString("N") + ".json");

    private static readonly ReleaseChannel TestChannel = new("a", "b");

    public void Dispose() => File.Delete(this.file);

    [Fact]
    public void OffersTheDefaultChannelFirstAndOnlyOnce() => Assert.Equal([LauncherInfo.DefaultChannel, LauncherInfo.DebugChannel, LauncherInfo.ExperimentalChannel, TestChannel],
                                                                          new LauncherSettings
                                                                          {
                                                                              Channels = [TestChannel, new ReleaseChannel("A", "B"), LauncherInfo.DefaultChannel]
                                                                          }.AllChannels);

    [Fact]
    public void ThePreferredMirrorIsSavedByName()
    {
        new LauncherSettings { PreferredMirror = ReleaseMirror.GITCODE }.Save(this.file);
        Assert.Contains("\"GitCode\"", File.ReadAllText(this.file));
        Assert.Equal(ReleaseMirror.GITCODE, LauncherSettings.Load(this.file).PreferredMirror);
        File.WriteAllText(this.file, "{}");
        Assert.Equal(ReleaseMirror.GITHUB, LauncherSettings.Load(this.file).PreferredMirror);
    }

    [Fact]
    public void TheLaunchArgumentsAreSaved()
    {
        new LauncherSettings { LaunchArguments = "-popupwindow -logFile \"my log.txt\"" }.Save(this.file);
        Assert.Equal("-popupwindow -logFile \"my log.txt\"",
                     LauncherSettings.Load(this.file).LaunchArguments);

        File.WriteAllText(this.file, "{}");
        Assert.Null(LauncherSettings.Load(this.file).LaunchArguments);
    }

    [Fact]
    public void ARepositoryFromBeforeChannelsIsStillOffered()
    {
        File.WriteAllText(this.file, """{ "repository": "o/r" }""");
        Assert.Equal([LauncherInfo.DefaultChannel, LauncherInfo.DebugChannel, LauncherInfo.ExperimentalChannel, new ReleaseChannel("o", "r")],
                     LauncherSettings.Load(this.file).AllChannels);
    }

    [Fact]
    public void ChannelsSurviveASave()
    {
        new LauncherSettings { Channels = [TestChannel], Repository = TestChannel }.Save(this.file);
        LauncherSettings loaded = LauncherSettings.Load(this.file);
        Assert.Equal([TestChannel], loaded.Channels);
        Assert.Equal(TestChannel, loaded.Repository);
    }
}
