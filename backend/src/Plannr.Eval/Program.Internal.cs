// Keeps the top-level Program internal. Plannr.Services references ASP.NET (D47), which would
// otherwise make it public and clash with Plannr.Api's Program in the tests (issue #40).
internal partial class Program;
