// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json.Serialization;

namespace Wonder.Workspace;

/// <summary>Distances from the chosen horizontal and vertical borders, as fractions of the panel slot.</summary>
public readonly record struct PanelControlPosition(
    [property: JsonRequired] bool FromRight,
    [property: JsonRequired] bool FromBottom,
    [property: JsonRequired] double X,
    [property: JsonRequired] double Y);
