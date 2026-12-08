using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Reeve.CommentAnalyzer;

namespace Reeve.CommentAnalyzer.Tests;

public sealed class NoCommentsAnalyzerTests
{
    [Fact]
    public async Task A_line_comment_is_reported_at_the_comment()
    {
        var diagnostics = await Analyze("class C\n{\n    // explains nothing\n    int F() => 1;\n}\n");

        var diagnostic = diagnostics.Should().ContainSingle().Subject;
        diagnostic.Id.Should().Be("REEVE0103");
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.Location.GetLineSpan().StartLinePosition.Line.Should().Be(2);
    }

    [Fact]
    public async Task A_block_comment_is_reported()
    {
        var diagnostics = await Analyze("class C\n{\n    /* explains nothing */\n    int F() => 1;\n}\n");

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("REEVE0103");
    }

    [Fact]
    public async Task A_comment_after_code_on_the_same_line_is_reported()
    {
        var diagnostics = await Analyze("class C\n{\n    int F() => 1; // one\n}\n");

        diagnostics.Should().ContainSingle();
    }

    [Fact]
    public async Task Every_comment_of_a_file_is_reported()
    {
        var diagnostics = await Analyze("// a\nclass C\n{\n    /* b */ int F() => 1; // c\n}\n");

        diagnostics.Should().HaveCount(3);
    }

    [Fact]
    public async Task Documentation_comments_are_not_reported()
    {
        var source = "/// <summary>The type.</summary>\npublic class C\n{\n    /** <summary>The member.</summary> */\n    public int F() => 1;\n}\n";

        var diagnostics = await Analyze(source);

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task Documentation_comments_are_not_reported_when_the_compiler_does_not_parse_them()
    {
        var source = "/// <summary>The type.</summary>\npublic class C\n{\n    /** <summary>The member.</summary> */\n    public int F() => 1;\n}\n";

        var diagnostics = await Analyze(source, documentationMode: DocumentationMode.None);

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task An_empty_block_comment_is_reported_because_it_is_not_a_documentation_comment()
    {
        var diagnostics = await Analyze("class C\n{\n    /**/ int F() => 1;\n}\n", documentationMode: DocumentationMode.None);

        diagnostics.Should().ContainSingle();
    }

    [Fact]
    public async Task A_comment_is_reported_when_the_compiler_does_not_parse_documentation()
    {
        var diagnostics = await Analyze("class C\n{\n    // explains nothing\n    int F() => 1;\n}\n", documentationMode: DocumentationMode.None);

        diagnostics.Should().ContainSingle();
    }

    [Theory]
    [InlineData("#nullable enable // why\nclass C { }\n")]
    [InlineData("#pragma warning disable CS0169 // unused\nclass C { }\n")]
    [InlineData("class C\n{\n#if DEBUG\n    int f;\n#endif // debug only\n}\n")]
    public async Task A_comment_that_trails_a_directive_is_reported(string source)
    {
        foreach (var mode in new[] { DocumentationMode.None, DocumentationMode.Parse, DocumentationMode.Diagnose })
        {
            var diagnostics = await Analyze(source, documentationMode: mode);

            diagnostics.Should().ContainSingle($"the comment sits in a directive in {mode} mode");
        }
    }

    [Theory]
    [InlineData("public class C\n{\n    public void F()\n    {\n        /// explains the hack\n        var x = 1;\n    }\n}\n")]
    [InlineData("public class C\n{\n    public void F()\n    {\n        /** explains the hack */\n        var x = 1;\n    }\n}\n")]
    [InlineData("public class C\n{\n    /// <summary>Hidden.</summary>\n    private int f;\n}\n")]
    [InlineData("public class C\n{\n    /// <summary>Hidden.</summary>\n    internal int F() => 1;\n}\n")]
    [InlineData("public class C\n{\n    /// <summary>Hidden.</summary>\n    int F() => 1;\n}\n")]
    [InlineData("/// <summary>Hidden.</summary>\ninternal class C { }\n")]
    [InlineData("/// <summary>Hidden.</summary>\nclass C { }\n")]
    [InlineData("internal class C\n{\n    /// <summary>Hidden.</summary>\n    public int F() => 1;\n}\n")]
    [InlineData("internal interface I { void M(); }\ninternal class C : I\n{\n    /// <inheritdoc/>\n    void I.M() { }\n}\n")]
    [InlineData("public class C\n{\n    private class N\n    {\n        /// <summary>Hidden.</summary>\n        public int F() => 1;\n    }\n}\n")]
    [InlineData("public class C\n{\n    /// <summary>Hidden.</summary>\n    private protected int F() => 1;\n}\n")]
    [InlineData("public class C\n{\n    /*** banner ***/\n    public int F() => 1;\n}\n")]
    [InlineData("public class C\n{\n    //// banner\n    public int F() => 1;\n}\n")]
    [InlineData("public class C\n{\n    public int F() => 1; /// trailing\n}\n")]
    public async Task A_documentation_comment_that_is_not_on_an_externally_visible_declaration_is_reported(string source)
    {
        foreach (var mode in new[] { DocumentationMode.None, DocumentationMode.Parse })
        {
            var diagnostics = await Analyze(source, documentationMode: mode);

            diagnostics.Should().NotBeEmpty($"the comment is not documentation of visible API in {mode} mode");
        }
    }

    [Theory]
    [InlineData("/// <summary>T.</summary>\npublic class C\n{\n    /// <summary>F.</summary>\n    public int F() => 1;\n}\n")]
    [InlineData("public class C\n{\n    /// <summary>F.</summary>\n    protected int F() => 1;\n    /// <summary>G.</summary>\n    protected internal int G() => 1;\n}\n")]
    [InlineData("public class C\n{\n    /// <summary>N.</summary>\n    public class N\n    {\n        /// <summary>F.</summary>\n        [System.Obsolete]\n        public int F() => 1;\n    }\n}\n")]
    [InlineData("/// <summary>E.</summary>\npublic enum E\n{\n    /// <summary>A.</summary>\n    A,\n}\n")]
    [InlineData("public class C\n{\n    /// <summary>F.</summary>\n    public int F;\n    /// <summary>P.</summary>\n    public int P { get; }\n}\n")]
    [InlineData("/// <summary>I.</summary>\npublic interface I\n{\n    /// <summary>M.</summary>\n    int M();\n}\n")]
    [InlineData("/// <summary>R.</summary>\npublic sealed record R(int A);\n")]
    [InlineData("public interface I { void M(); int P { get; } }\npublic class C : I\n{\n    /// <inheritdoc/>\n    void I.M() { }\n    /// <inheritdoc/>\n    int I.P => 1;\n}\n")]
    public async Task A_documentation_comment_on_an_externally_visible_declaration_is_not_reported(string source)
    {
        foreach (var mode in new[] { DocumentationMode.None, DocumentationMode.Parse })
        {
            var diagnostics = await Analyze(source, documentationMode: mode);

            diagnostics.Should().BeEmpty($"the declaration is visible outside the assembly in {mode} mode");
        }
    }

    [Fact]
    public async Task Preprocessor_and_pragma_directives_are_not_reported()
    {
        var source = "#nullable enable\n#pragma warning disable CS0169\n#region Fields\nclass C\n{\n#if DEBUG\n    int f;\n#endif\n}\n#endregion\n";

        var diagnostics = await Analyze(source);

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task Comment_markers_inside_literals_are_not_reported()
    {
        var source = "class C\n{\n    string F() => \"// not a comment /* nor this */\";\n}\n";

        var diagnostics = await Analyze(source);

        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Types.g.cs")]
    [InlineData("Types.generated.cs")]
    [InlineData("Form.designer.cs")]
    public async Task A_generated_file_is_not_reported(string path)
    {
        var diagnostics = await Analyze("// generated\nclass C\n{\n    /* body */ int F() => 1;\n}\n", path);

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task A_file_with_an_auto_generated_header_is_not_reported()
    {
        var diagnostics = await Analyze("// <auto-generated>\n//     Produced by a tool.\n// </auto-generated>\nclass C\n{\n    // body\n    int F() => 1;\n}\n");

        diagnostics.Should().BeEmpty();
    }

    private static async Task<IReadOnlyList<Diagnostic>> Analyze(string source, string path = "Source.cs",
        DocumentationMode documentationMode = DocumentationMode.Parse)
    {
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(documentationMode: documentationMode), path: path);
        var compilation = CSharpCompilation.Create("Probe", [tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var withAnalyzers = compilation.WithAnalyzers([new NoCommentsAnalyzer()]);
        var all = await withAnalyzers.GetAllDiagnosticsAsync();
        return [.. all.Where(d => d.Id == NoCommentsAnalyzer.DiagnosticId)];
    }
}
