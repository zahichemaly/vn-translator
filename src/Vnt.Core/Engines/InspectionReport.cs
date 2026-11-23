namespace Vnt.Core.Engines;

/// <summary>What <c>vnt inspect</c> found: titled sections of label/value rows, and conclusions.</summary>
/// <param name="Engine">
/// The engine as precisely as the game shows it, such as "KiriKiri Z (krkr.exe)"; null when only the engine's name
/// is known.
/// </param>
public sealed record InspectionReport(IReadOnlyList<InspectionSection> Sections, IReadOnlyList<string> Findings, string? Engine = null);

public sealed record InspectionSection(string Title, IReadOnlyList<InspectionRow> Rows);

public sealed record InspectionRow(string Label, string Value);
