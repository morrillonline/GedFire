namespace GedCore.Apply;

/// <summary>An op that can only be judged against the tree as earlier ops left it, refused while it applies.</summary>
internal sealed class OpRefusedException(string message) : InvalidOperationException(message);
