using System.Windows.Controls;
using YtmBar.Shell;

namespace YtmBar.Tests;

public sealed class QuickTipsTests
{
    // 09.11.2026: стандартная подсказка включалась обратно при уходе курсора, и над обложкой всплывали две сразу.
    [Fact]
    public void Own_KeepsStandardTipOffWhileEnabled_AndBackWhenDisabled()
    {
        RunSta(() =>
        {
            var button = new Button { ToolTip = "Открыть плеер" };

            QuickTips.Own(button);
            QuickTips.Own(button);
            var whileEnabled = ToolTipService.GetIsEnabled(button);
            button.IsEnabled = false;
            var whenDisabled = ToolTipService.GetIsEnabled(button);
            button.IsEnabled = true;

            Assert.False(whileEnabled);
            Assert.True(whenDisabled);
            Assert.False(ToolTipService.GetIsEnabled(button));
        });
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
            throw error;
    }
}
