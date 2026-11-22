namespace Vnt.Core.Engines;

/// <summary>What <c>vnt inspect</c> found: titled sections of label/value rows, and conclusions.</summary>
public sealed record InspectionReport(IReadOnlyList<InspectionSection> Sections, IReadOnlyList<string> Findings);

public sealed record InspectionSection(string Title, IReadOnlyList<InspectionRow> Rows);

public sealed record InspectionRow(string Label, string Value);
