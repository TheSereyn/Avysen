namespace Avysen.Core.Records;

/// <summary>A change was refused because it breaks a rule. The message says why, in words the UI can show.</summary>
public sealed class RuleException(string message) : Exception(message);
