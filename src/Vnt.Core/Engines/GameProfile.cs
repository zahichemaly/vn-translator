using System.Text.Json.Nodes;

namespace Vnt.Core.Engines;

/// <summary>
/// Per-game settings from the <c>profile</c> section of project.json, such as speaker patterns or wrap width.
/// Each engine reads the values it understands.
/// </summary>
public sealed class GameProfile
{
    public GameProfile(JsonObject values)
    {
        Values = values;
    }

    public JsonObject Values { get; }
}
