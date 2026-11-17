namespace AG2.Core;

public sealed record ModelPreviewRequest(long Revision, string SourceFile, string Document, string Compiler, string Game, int OwnerProcessId);
