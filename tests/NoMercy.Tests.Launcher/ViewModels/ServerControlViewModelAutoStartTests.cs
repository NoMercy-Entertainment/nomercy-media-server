using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;
using NoMercy.Tests.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public class ServerControlViewModelAutoStartTests
{
    private sealed class FakeUserAutoStart : IUserAutoStart
    {
        public bool Enabled { get; private set; }

        public bool IsEnabled() => Enabled;

        public bool Set(bool enabled)
        {
            Enabled = enabled;
            return true;
        }
    }

    [Fact]
    public async Task Toggle_WithAServiceInstalled_WritesTheSignedInUsersStartupEntryNotTheServers()
    {
        await using ScriptedManagementServer server = new(_ => (200, "{}"));
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        FakeUserAutoStart userAutoStart = new();
        ServerControlViewModel viewModel = new(
            connection,
            new ServerProcessLauncher(() => Task.FromResult(true), null, () => false)
        )
        {
            LiveStatus = false,
            UserAutoStart = userAutoStart,
        };

        await viewModel.ToggleAutoStartAsync(true);

        userAutoStart.Enabled.Should().BeTrue();
        viewModel.AutoStartEnabled.Should().BeTrue();
        server.Requests.Should().NotContain(line => line.Contains("/manage/autostart"));
    }
}
