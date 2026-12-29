using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class YtmUrlsTests
{
    [Theory]
    [InlineData("4NRXx6U8ABQ", true)]
    [InlineData("JGwWNGJdvx8", true)]
    [InlineData("short", false)]
    [InlineData("4NRXx6U8ABQ'); alert(1); //", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidVideoId_AcceptsOnlyElevenSafeChars(string? id, bool expected) =>
        Assert.Equal(expected, YtmUrls.IsValidVideoId(id));

    [Theory]
    [InlineData("https://music.youtube.com/watch?v=x", true)]
    [InlineData("http://music.youtube.com/", false)]
    [InlineData("https://music.youtube.com.evil.com/", false)]
    [InlineData("https://www.youtube.com/", false)]
    public void IsFromYtMusic_TrustsOnlyHttpsYtMusic(string url, bool expected) =>
        Assert.Equal(expected, YtmUrls.IsFromYtMusic(url));
}

public sealed class LinkPolicyTests
{
    [Theory]
    [InlineData("https://music.youtube.com/library")]
    [InlineData("https://accounts.google.com/ServiceLogin?service=youtube")]
    [InlineData("https://accounts.google.ru/accounts/SetSID?ssdc=1")]
    [InlineData("https://accounts.google.com.ua/accounts/SetSID")]
    [InlineData("https://www.youtube.com/signin?action_handle_signin=true")]
    public void SignInAndYtMusic_StayInApp(string url) =>
        Assert.Equal(LinkTarget.InApp, LinkPolicy.Classify(url));

    [Theory]
    [InlineData("https://www.instagram.com/theweeknd")]
    [InlineData("https://google.com.evil.example/")]
    [InlineData("https://notgoogle.com/")]
    [InlineData("https://sites.google.com/view/x")]
    [InlineData("https://script.google.com/macros/s/x/exec")]
    [InlineData("https://google.xyz/")]
    [InlineData("https://accounts.google.top/")]
    [InlineData("http://accounts.google.com/ServiceLogin")]
    public void OtherSites_OpenInBrowser(string url) =>
        Assert.Equal(LinkTarget.External, LinkPolicy.Classify(url));

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows")]
    [InlineData("not a url")]
    [InlineData(null)]
    public void NonWebLinks_AreBlocked(string? url) =>
        Assert.Equal(LinkTarget.Blocked, LinkPolicy.Classify(url));
}

public sealed class LinkForLogTests
{
    [Theory]
    [InlineData("https://accounts.google.com/signin?Email=a%40b.c&token=secret", "https://accounts.google.com")]
    [InlineData("file:///C:/Users/me/secret.txt", "file:")]
    [InlineData("не адрес", "без адреса")]
    public void KeepsOnlyTheSite(string url, string expected) => Assert.Equal(expected, LinkPolicy.ForLog(url));
}

public sealed class RestartArgumentsTests
{
    private static readonly DateTime Now = new(2026, 12, 29, 23, 0, 0);

    private static string[] Args(int? volume, SleepTimer timer) => RestartArguments.Format(volume, timer, Now).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void Minutes_AreTheRemainingOnes_RoundedUp()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Minutes, 30, Now.AddMinutes(-17.5), "a");

        var args = Args(64, timer);

        Assert.Equal((SleepChoice.Minutes, 13), RestartArguments.Sleep(args));
        Assert.Equal(64, RestartArguments.Volume(args));
    }

    [Fact]
    public void Tracks_AreTheRemainingOnes()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Tracks, 3, Now, "a");
        timer.Due(Now, "b");

        Assert.Equal((SleepChoice.Tracks, 2), RestartArguments.Sleep(Args(null, timer)));
    }

    [Fact]
    public void Again_KeepsOnlyWhatWasNotUsedYet() =>
        Assert.Equal(" --resume-volume=64 --resume-sleep=Tracks:2",
            RestartArguments.Again(["--tray", "--restarted", "--resume-volume=64", "--resume-sleep=Tracks:2"]));

    [Fact]
    public void NothingToResume_NoArguments() => Assert.Empty(Args(null, new SleepTimer()));

    [Theory]
    [InlineData("--resume-volume=101")]
    [InlineData("--resume-volume=x")]
    [InlineData("--resume-sleep=Minutes")]
    [InlineData("--resume-sleep=Minutes:0")]
    [InlineData("--resume-sleep=Off:5")]
    public void BadValues_AreIgnored(string arg)
    {
        Assert.Null(RestartArguments.Volume([arg]));
        Assert.Null(RestartArguments.Sleep([arg]));
    }
}

public sealed class AutostartTaskTests
{
    private static string Xml(string exe) => YtmBar.Shell.Autostart.TaskXml(exe, "S-1-5-21-1");

    [Fact]
    public void Stamp_ChangesWithTheTask_ButNotWithCaseOfThePath()
    {
        var stamp = YtmBar.Shell.Autostart.TaskStamp(Xml(@"C:\Apps\YtmBar.exe"));

        Assert.Equal(stamp, YtmBar.Shell.Autostart.TaskStamp(Xml(@"c:\apps\ytmbar.EXE")));
        Assert.NotEqual(stamp, YtmBar.Shell.Autostart.TaskStamp(Xml(@"C:\Apps\YtmBar.exe").Replace("<Priority>4", "<Priority>5")));
    }

    [Fact]
    public void Stamp_IsWrittenIntoTheTask()
    {
        var xml = Xml(@"C:\Apps\YtmBar.exe");

        var version = System.Xml.Linq.XDocument.Parse(YtmBar.Shell.Autostart.WithStamp(xml)).Descendants().Single(e => e.Name.LocalName == "Version");

        Assert.Equal(YtmBar.Shell.Autostart.TaskStamp(xml), version.Value);
    }

    // Проверяет сам Windows: поле «Версия» принято и читается обратно. Задание не регистрируется.
    [Fact]
    public void Stamp_IsReadBackByTheScheduler()
    {
        var xml = Xml(@"C:\Apps\YtmBar.exe");
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        service.Connect();
        dynamic task = service.NewTask(0);

        task.XmlText = YtmBar.Shell.Autostart.WithStamp(xml);

        Assert.Equal(YtmBar.Shell.Autostart.TaskStamp(xml), (string)task.RegistrationInfo.Version);
    }

    // Настоящий ответ Планировщика о задании, которого нет.
    [Fact]
    public void MissingTask_IsToldFromAFailure()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        service.Connect();
        dynamic folder = service.GetFolder(@"\");

        var missing = Assert.ThrowsAny<Exception>(() => { _ = folder.GetTask("YTM Bar test " + Guid.NewGuid()); });

        Assert.True(YtmBar.Shell.Autostart.IsTaskMissing(missing));
        Assert.False(YtmBar.Shell.Autostart.IsTaskMissing(new System.Runtime.InteropServices.COMException("x", unchecked((int)0x800706BA))));
    }
}

public sealed class PageErrorTests
{
    [Fact]
    public void TryParse_ReadsMessage() =>
        Assert.Equal("mix-button: boom", PageError.TryParse("""{"type":"error","message":"mix-button: boom"}"""));

    [Fact]
    public void TryParse_CutsLongMessages() =>
        Assert.Equal(PageError.MaxLength, PageError.TryParse($$"""{"type":"error","message":"{{new string('x', 900)}}"}""")!.Length);

    [Theory]
    [InlineData("""{"type":"state","title":"x"}""")]
    [InlineData("""{"type":"error","message":5}""")]
    [InlineData("broken")]
    public void TryParse_IgnoresOtherMessages(string json) =>
        Assert.Null(PageError.TryParse(json));
}

public sealed class PlayerStateTests
{
    private const string Sample =
        """{"type":"state","videoId":"4NRXx6U8ABQ","title":"Blinding Lights","artist":"The Weeknd","artwork":"https://lh3.googleusercontent.com/x","playing":true,"position":42,"duration":200,"playlistId":"RDAMVM4NRXx6U8ABQ","signedIn":true}""";

    [Fact]
    public void Parse_ReadsAllFields()
    {
        var s = PlayerState.Parse(Sample);

        Assert.NotNull(s);
        Assert.Equal("Blinding Lights", s.Title);
        Assert.Equal("The Weeknd", s.Artist);
        Assert.True(s.Playing);
        Assert.Equal(42, s.Position);
        Assert.Equal(200, s.Duration);
        Assert.True(s.HasTrack);
    }

    [Fact]
    public void Parse_ReadsLikeVideoAndMixFlags()
    {
        var s = PlayerState.Parse(
            """{"type":"state","videoId":"4NRXx6U8ABQ","title":"x","likeStatus":"DISLIKE","hasVideo":true,"videoMode":true,"mixActive":true,"autoplay":true,"mini":true}""");

        Assert.NotNull(s);
        Assert.Equal(LikeStatus.Dislike, s.Like);
        Assert.True(s.HasVideo && s.MixActive && s.Mini);
    }

    [Fact]
    public void Parse_ReadsVolumeRepeatAndChips()
    {
        var s = PlayerState.Parse(
            """{"type":"state","volume":160,"muted":true,"repeat":"ONE","chips":[{"text":"Все","selected":true},{"text":"Редкие треки","selected":false},{"text":"  "},5]}""");

        Assert.NotNull(s);
        Assert.Equal(100, s.Volume);
        Assert.True(s.Muted);
        Assert.Equal(RepeatMode.One, s.Repeat);
        Assert.Equal([new MixChip("Все", true), new MixChip("Редкие треки", false)], s.MixChips);
    }

    [Fact]
    public void Parse_LimitsChipCountAndLength()
    {
        var chips = string.Join(",", Enumerable.Range(0, 50).Select(i => $$"""{"text":"{{new string('x', 100)}}"}"""));
        var s = PlayerState.Parse($$"""{"type":"state","chips":[{{chips}}]}""");

        Assert.Equal(30, s!.MixChips.Count);
        Assert.All(s.MixChips, c => Assert.Equal(40, c.Text.Length));
    }

    [Theory]
    [InlineData("LIKE", LikeStatus.Like)]
    [InlineData("INDIFFERENT", LikeStatus.Indifferent)]
    [InlineData("", LikeStatus.Unknown)]
    [InlineData("SOMETHING_NEW", LikeStatus.Unknown)]
    public void Parse_MapsLikeStatus(string raw, LikeStatus expected) =>
        Assert.Equal(expected, PlayerState.Parse($$"""{"type":"state","likeStatus":"{{raw}}"}""")!.Like);

    [Theory]
    [InlineData("""{"type":"other"}""")]
    [InlineData("[1,2]")]
    [InlineData("not json")]
    public void Parse_ReturnsNull_ForNonStateMessages(string json) =>
        Assert.Null(PlayerState.Parse(json));

    [Fact]
    public void Parse_TreatsWrongTypesAsEmpty()
    {
        var s = PlayerState.Parse("""{"type":"state","title":5,"playing":"yes","position":"x"}""");

        Assert.NotNull(s);
        Assert.Equal("", s.Title);
        Assert.False(s.Playing);
        Assert.Equal(0, s.Position);
        Assert.False(s.HasTrack);
    }

    [Fact]
    public void ToTrayText_FitsWindowsLimit()
    {
        var s = PlayerState.Parse(Sample)! with { Title = new string('a', 300) };

        var text = s.ToTrayText();

        Assert.Equal(PlayerState.TrayTextLimit, text.Length);
        Assert.EndsWith("…", text);
    }

    [Fact]
    public void ToTrayText_ShowsAppName_WhenNothingPlays() =>
        Assert.Equal("YTM Bar", PlayerState.Empty.ToTrayText());

    [Fact]
    public void Widget_ShowsAppName_WhenNoTrack()
    {
        Assert.Equal("YTM Bar", PlayerState.Empty.WidgetTitle);
        Assert.Equal("Песня не выбрана", PlayerState.Empty.WidgetSubtitle);
    }

    [Fact]
    public void Widget_ShowsSong_WhenTrackIsKnown()
    {
        var s = PlayerState.Parse(Sample)!;

        Assert.Equal("Blinding Lights", s.WidgetTitle);
        Assert.Equal("The Weeknd", s.WidgetSubtitle);
    }
}

public sealed class AutostartTests
{
    [Theory]
    [InlineData(@"""C:\Users\me\AppData\Local\Programs\YtmBar\YtmBar.exe"" --tray", @"C:\Users\me\AppData\Local\Programs\YtmBar\YtmBar.exe")]
    [InlineData(@"C:\Apps\YtmBar.exe --tray", @"C:\Apps\YtmBar.exe")]
    [InlineData(@"""C:\Apps\YtmBar.exe""", @"C:\Apps\YtmBar.exe")]
    public void ExePathOf_TakesExeFromRunCommand(string command, string expected) =>
        Assert.Equal(expected, YtmBar.Shell.Autostart.ExePathOf(command));

    [Theory]
    [InlineData(@"D:\YtmBar\YtmBar.exe", true, false)]   // portable не трогает автозапуск установленной версии
    [InlineData(@"C:\Programs\YtmBar\YtmBar.exe", true, true)]   // своя запись удаляется
    [InlineData(@"D:\YtmBar\YtmBar.exe", false, true)]  // запись на удалённую программу удаляется
    public void ShouldRemove_OnlyOwnOrDeadEntry(string ownExe, bool targetExists, bool expected) =>
        Assert.Equal(expected, YtmBar.Shell.Autostart.ShouldRemove(@"C:\Programs\YtmBar\YtmBar.exe", ownExe,
            _ => targetExists));

    [Theory]
    [InlineData(@"C:\Users\me\ytm-bar\dist\app\YtmBar.exe", true)]
    [InlineData(@"C:\Users\me\ytm-bar\src\YtmBar\bin\Release\net10.0-windows\YtmBar.exe", true)]
    [InlineData(@"C:\Users\me\AppData\Local\Programs\YtmBar\YtmBar.exe", false)]
    [InlineData(@"D:\Music\YtmBar\YtmBar.exe", false)]
    public void IsBuildFolder_OnlyForBuildOutput(string exe, bool expected) =>
        Assert.Equal(expected, YtmBar.Shell.Autostart.IsBuildFolder(exe));

    [Theory]
    [InlineData(new byte[] { 2, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 3, 0x60, 0xA2, 0xB2 }, true)]   // выключено в диспетчере задач
    [InlineData(null, false)]
    public void IsDisabledMark_ReadsWindowsChoice(byte[]? mark, bool expected) =>
        Assert.Equal(expected, YtmBar.Shell.Autostart.IsDisabledMark(mark));

    [Theory]
    [InlineData(new string[0], true)]
    [InlineData(new[] { "--tray" }, false)]
    [InlineData(new[] { "--tray", "--restarted" }, false)]
    public void SecondStart_OpensWindowUnlessStartedToTray(string[] args, bool expected) =>
        Assert.Equal(expected, YtmBar.Shell.Autostart.AsksToShowWindow(args));

    [Fact]
    public void TaskXml_StartsThisUserToTrayWithNormalPriority()
    {
        var doc = System.Xml.Linq.XDocument.Parse(YtmBar.Shell.Autostart.TaskXml(@"C:\Apps\Y&M Bar\YtmBar.exe", "S-1-5-21-1"));
        System.Xml.Linq.XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        var exec = doc.Descendants(ns + "Exec").Single();
        Assert.Equal(@"C:\Apps\Y&M Bar\YtmBar.exe", exec.Element(ns + "Command")!.Value);
        Assert.Equal("--tray", exec.Element(ns + "Arguments")!.Value);
        Assert.Equal(@"C:\Apps\Y&M Bar", exec.Element(ns + "WorkingDirectory")!.Value);
        Assert.Equal("S-1-5-21-1", doc.Descendants(ns + "LogonTrigger").Single().Element(ns + "UserId")!.Value);
        Assert.Equal("4", doc.Descendants(ns + "Priority").Single().Value);
        Assert.Equal("PT0S", doc.Descendants(ns + "ExecutionTimeLimit").Single().Value);
        Assert.Equal("false", doc.Descendants(ns + "DisallowStartIfOnBatteries").Single().Value);
    }

    [Fact]
    public void NeedsApproval_WhenWindowsHasNoMark() => Assert.True(YtmBar.Shell.Autostart.NeedsApproval(null));

    [Fact]
    public void NeedsApproval_KeepsUserChoiceFromTaskManager() =>
        Assert.False(YtmBar.Shell.Autostart.NeedsApproval([3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
}

public sealed class AppPathsTests
{
    [Fact]
    public void DataRoot_IsNextToExe_ForPortableVersion() =>
        Assert.Equal(@"D:\YtmBar\Data",
            AppPaths.ChooseDataRoot(@"D:\YtmBar", @"C:\Users\me\AppData\Local", f => f == @"D:\YtmBar\portable.txt"));

    [Fact]
    public void DataRoot_IsLocalAppData_ForInstalledVersion() =>
        Assert.Equal(@"C:\Users\me\AppData\Local\YtmBar",
            AppPaths.ChooseDataRoot(@"C:\Programs\YtmBar", @"C:\Users\me\AppData\Local", _ => false));

    [Fact]
    public void StartupInfo_ShowsBuildWindowsAndLaunch() =>
        Assert.Equal("YTM Bar 1.0.0 (99d4e0e), Windows 10.0.26300, установленная, --tray",
            StartupInfo.Format("1.0.0+99d4e0e5abc", new Version(10, 0, 26300), portable: false, ["--tray"]));

    [Fact]
    public void Log_ArchiveFilesLieNextToCurrent() =>
        Assert.Equal(@"C:\data\log.2.txt", Log.ArchiveFile(@"C:\data\log.txt", 2));

    [Fact]
    public void Log_Rotate_KeepsFiveFilesAndDropsOldest()
    {
        var dir = TestFiles.Dir("rotate");
        Directory.CreateDirectory(dir);
        try
        {
            var log = Path.Combine(dir, "log.txt");
            for (var i = 1; i <= 7; i++)
            {
                File.WriteAllText(log, $"запуск {i}");
                Log.Rotate(log);
            }

            var names = Directory.GetFiles(dir).Select(f => Path.GetFileName(f)).Order().ToArray();
            Assert.Equal(["log.1.txt", "log.2.txt", "log.3.txt", "log.4.txt"], names);
            Assert.Equal("запуск 7", File.ReadAllText(Log.ArchiveFile(log, 1)));
            Assert.Equal("запуск 4", File.ReadAllText(Log.ArchiveFile(log, 4)));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
