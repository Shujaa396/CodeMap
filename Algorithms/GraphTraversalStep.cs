using CodeMap.Models;

namespace CodeMap.Algorithms;

public sealed record GraphTraversalStep(CodeComponent Component, int Level, string? ParentComponentId);
