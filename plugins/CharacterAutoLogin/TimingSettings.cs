using Dalamud.Configuration;

namespace CharacterAutoLogin;

internal sealed class TimingSettings : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public int CountdownSeconds { get; set; } = 10;
    public int ActionDelaySeconds { get; set; } = 2;
}
