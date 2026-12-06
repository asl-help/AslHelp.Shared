; Unshipped analyzer release
; https://github.com/dotnet/roslyn/blob/main/src/RoslynAnalyzers/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
ASLOPT001 | AslHelp.Options | Warning | Validation attribute doesn't fit the option
ASLOPT002 | AslHelp.Options | Warning | Length rules are invalid
ASLOPT003 | AslHelp.Options | Warning | Range bounds are invalid
ASLOPT004 | AslHelp.Options | Warning | Pattern is invalid
ASLOPT005 | AslHelp.Options | Warning | Key is invalid
ASLOPT006 | AslHelp.Options | Warning | Choice alias is invalid
ASLOPT007 | AslHelp.Options | Warning | Enum can't be read as a choice
ASLOPT008 | AslHelp.Options | Warning | RequiredWhen is invalid
ASLOPT009 | AslHelp.Options | Warning | RequiredAnyOf is invalid
ASLOPT010 | AslHelp.Options | Warning | Type can't be read as options
