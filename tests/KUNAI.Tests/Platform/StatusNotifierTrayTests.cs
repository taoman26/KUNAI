using KUNAI.Core.Domain;
using KUNAI.Platform.Linux.Tray;
using KUNAI.UI.Tray;

namespace KUNAI.Tests.Platform;

public class StatusNotifierTrayTests
{
    [Fact]
    public void ToArgb_ReordersBgraIntoNetworkOrderArgb()
    {
        // B,G,R,A = 1,2,3,4 → A,R,G,B = 4,3,2,1
        var image = new BgraImage(1, 1, new byte[] { 1, 2, 3, 4 });

        Assert.Equal(new byte[] { 4, 3, 2, 1 }, StatusNotifierTray.ToArgb(image));
    }

    [Fact]
    public void RootMenuItem_DeclaresSubmenuChildren()
    {
        // Enlightenment などは、ルートに children-display = submenu が無いとメニューを開かない。
        var properties = DBusMenuLayout.Properties(null);

        Assert.Equal("submenu", properties["children-display"]);
    }

    [Fact]
    public void Separator_HasTypeSeparatorAndNoLabel()
    {
        var properties = DBusMenuLayout.Properties(TrayMenuEntry.Separator(3));

        Assert.Equal("separator", properties["type"]);
        Assert.False(properties.ContainsKey("label"));
    }

    [Fact]
    public void Item_HasLabelEnabledAndVisible()
    {
        var properties = DBusMenuLayout.Properties(new TrayMenuEntry(2, "Connect", Enabled: false));

        Assert.Equal("Connect", properties["label"]);
        Assert.Equal(false, properties["enabled"]);
        Assert.Equal(true, properties["visible"]);
    }

    [Fact]
    public void TrayMenu_HasShowConnectSeparatorExit_WithUniqueIds()
    {
        var menu = SniTrayBackend.BuildMenu("Disconnect", connectEnabled: true);

        Assert.Equal(new[] { "Show KUNAI", "Disconnect", "", "Exit" }, menu.Select(e => e.Label));
        Assert.True(menu[2].IsSeparator);
        Assert.Equal(menu.Count, menu.Select(e => e.Id).Distinct().Count());
        Assert.DoesNotContain(menu, e => e.Id == 0); // 0 はルート
    }

    [Fact]
    public void TrayMenu_ReflectsWhetherConnectIsAvailable()
    {
        Assert.False(SniTrayBackend.BuildMenu("Connect", connectEnabled: false)[1].Enabled);
    }

    [Fact]
    public void IconNames_AreDistinctPerState()
    {
        var names = Enum.GetValues<ConnectionState>().Select(SniTrayBackend.IconName).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal("kunai-tray-connecting", SniTrayBackend.IconName(ConnectionState.Connecting));
    }
}
