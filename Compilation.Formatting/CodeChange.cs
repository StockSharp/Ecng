namespace Ecng.Compilation.Formatting;

/// <summary>A replacement in the original document.</summary>
/// <param name="Offset">The zero-based starting offset.</param>
/// <param name="Length">The number of characters to replace.</param>
/// <param name="Text">The replacement text.</param>
public readonly record struct CodeChange(int Offset, int Length, string Text);
