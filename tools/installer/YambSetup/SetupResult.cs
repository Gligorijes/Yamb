namespace YambSetup;

internal sealed record SetupResult(bool Success, string Message, string? ExecutablePath = null, bool Canceled = false);
