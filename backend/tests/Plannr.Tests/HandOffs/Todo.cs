namespace Plannr.Tests.HandOffs;

/// <summary>
/// Why a hand-off test is skipped: the TODO it waits for. When you finish
/// one, search for its constant (Todo.H6_1, say), delete the
/// "(Skip = Todo.H6_1)" from each test that uses it, and run them. Once
/// nothing uses a constant, delete it too.
/// </summary>
internal static class Todo
{
    private const string Guide = " (docs/guides/hand-offs.md)";

    public const string H6_1 = "Un-skip after TODO(H6.1), the worker's wiring" + Guide;
    public const string H6_2 = "Un-skip after TODO(H6.2), the API's wiring" + Guide;
}
