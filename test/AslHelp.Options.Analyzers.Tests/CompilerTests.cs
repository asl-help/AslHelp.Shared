using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using System;
using System.Linq;
using System.Reflection;

namespace AslHelp.Options.Analyzers.Tests;

[TestFixture]
public class CompilerTests
{
    // The build of this project writes RoslynTestVersion into its metadata. Roslyn assembly versions end in .0.
    private static readonly Version _roslynTestVersion = Version.Parse(typeof(CompilerTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "RoslynTestVersion")
        .Value + ".0");

    // A run with -p:RoslynTestVersion=5.0.0 only checks the oldest compiler when that compiler is the one the tests load.
    [Test]
    public void Compiler_InTestRun_IsRoslynTestVersion()
    {
        Assert.That(typeof(CSharpCompilation).Assembly.GetName().Version, Is.EqualTo(_roslynTestVersion));
    }
}
