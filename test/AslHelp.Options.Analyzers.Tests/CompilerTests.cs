using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using System;
using System.Linq;
using System.Reflection;

namespace AslHelp.Options.Analyzers.Tests;

[TestFixture]
public class CompilerTests
{
    // Reads the version that the build writes into the metadata, and adds the `.0` that a Roslyn assembly version ends in.
    private static readonly Version _roslynTestVersion = Version.Parse(typeof(CompilerTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "RoslynTestVersion")
        .Value + ".0");

    // A run with `-p:RoslynTestVersion=5.0.0` only checks the oldest compiler if the tests load that compiler.
    [Test]
    public void Compiler_InTestRun_IsRoslynTestVersion()
    {
        Assert.That(typeof(CSharpCompilation).Assembly.GetName().Version, Is.EqualTo(_roslynTestVersion));
    }
}
