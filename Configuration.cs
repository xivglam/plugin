using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace Xivglam;

[Serializable]
public sealed class SavedDesign
{
    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public DateTime Updated { get; set; } = DateTime.UtcNow;
}

[Serializable]
public sealed class SavedPortrait
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public List<Guid> Tags { get; set; } = [];

    public DateTime Updated { get; set; } = DateTime.UtcNow;
}

[Serializable]
public sealed class PortraitTag
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public List<SavedDesign> Designs { get; set; } = [];

    public List<SavedPortrait> Portraits { get; set; } = [];

    public List<PortraitTag> PortraitTags { get; set; } = [];

    public string Language { get; set; } = string.Empty;

    public bool PortraitGrid { get; set; }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
