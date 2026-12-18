using System.Buffers;
using System.Xml;
using Cta.Contracts;
using static Cta.Core.ReportParsing;

namespace Cta.Core;

/// <summary>
/// An xUnit v2 XML report read as a stream in a single pass. Nothing per test stays in memory
/// (ADR-0007). The rules come from real reports of xunit.console, the xunit.v3 runner and
/// XunitXml.TestLogger (ADR-0014).
/// </summary>
public sealed class XUnitReport
{
    private const int Passed = 0;
    private const int Failed = 1;
    private const int Skipped = 2;
    private const int NotRun = 3;

    private static readonly string[] CounterNames = ["passed", "failed", "skipped", "not-run"];
    private static readonly SearchValues<char> PathSeparators = SearchValues.Create("/\\");

    private readonly string _path;

    private XUnitReport(string path, DateTimeOffset? started, DateTimeOffset? finished)
    {
        _path = path;
        Started = started;
        Finished = finished;
    }

    /// <summary>Known only from the xunit.v3 runner, older reports state no time zone.</summary>
    public DateTimeOffset? Started { get; }

    public DateTimeOffset? Finished { get; }

    public static XUnitReport Open(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        using var reader = CreateReader(path);
        reader.MoveToContent();
        if (reader.LocalName != "assemblies")
        {
            throw new InvalidDataException(
                $"Not an xUnit v2 XML report: root is <{reader.LocalName}>."
            );
        }

        return new XUnitReport(
            path,
            ReadZonedTime(reader, "start-rtf"),
            ReadZonedTime(reader, "finish-rtf")
        );
    }

    /// <summary>
    /// Reads tests one by one. Throws when the numbers differ from what the assemblies declare
    /// or when the run failed fatally, so an incomplete report can never pass as a complete one.
    /// </summary>
    public IEnumerable<TestResult> ReadResults()
    {
        using var reader = CreateReader(_path);
        reader.MoveToContent();

        int? declaredTotal = 0;
        var declared = new int?[] { 0, 0, 0, 0 };
        var counts = new int[CounterNames.Length];
        var total = 0;
        string? assembly = null;

        while (!reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            switch (reader.LocalName)
            {
                case "assembly":
                    assembly = FileName(reader.GetAttribute("name"));
                    declaredTotal +=
                        ReadCount(reader, "total")
                        ?? throw new InvalidDataException(
                            "xUnit XML assembly does not declare its total."
                        );
                    for (var i = 0; i < CounterNames.Length; i++)
                    {
                        declared[i] += ReadCount(reader, CounterNames[i]);
                    }

                    reader.Read();
                    break;
                case "assemblies" or "collection" or "errors":
                    reader.Read();
                    break;
                case "error" when reader.GetAttribute("type") == "fatal":
                    throw new InvalidDataException("xUnit XML report contains a fatal error.");
                case "test":
                    var result = Required(reader, "result");
                    var testResult = ReadTest(reader, result, assembly);
                    counts[CounterOf(result)]++;
                    total++;
                    yield return testResult;
                    break;
                default:
                    // A failed cleanup belongs to no test and changes no verdict.
                    reader.Skip();
                    break;
            }
        }

        EnsureCount(declaredTotal, total, "total");
        for (var i = 0; i < CounterNames.Length; i++)
        {
            EnsureCount(declared[i], counts[i], CounterNames[i]);
        }
    }

    private static TestResult ReadTest(XmlReader reader, string result, string? assembly)
    {
        var name = Required(reader, "name");
        var type = reader.GetAttribute("type");
        var method = reader.GetAttribute("method");
        var duration = ReadSeconds(reader, "time");

        string? exceptionType = null;
        string? message = null;
        string? stackTrace = null;
        string? output = null;

        using (var test = reader.ReadSubtree())
        {
            test.Read();
            test.Read();
            while (!test.EOF)
            {
                if (test.NodeType != XmlNodeType.Element)
                {
                    test.Read();
                    continue;
                }

                // ReadElementContentAsString and Skip already move to the next node.
                switch (test.LocalName)
                {
                    case "failure":
                        exceptionType = test.GetAttribute("exception-type");
                        test.Read();
                        break;
                    case "message" or "reason":
                        message = test.ReadElementContentAsString();
                        break;
                    case "stack-trace":
                        stackTrace = test.ReadElementContentAsString();
                        break;
                    case "output":
                        output = test.ReadElementContentAsString();
                        break;
                    default:
                        test.Skip();
                        break;
                }
            }
        }

        reader.Read();

        return new TestResult
        {
            TestCase = new TestCase
            {
                // The logger leaves parameters out of the name, but not out of the method.
                FullName =
                    method?.Contains('(', StringComparison.Ordinal) == true
                        ? $"{type}.{method}"
                        : name,
                AssemblyName = assembly,
                ClassName = type,
                MethodName = method is null ? null : WithoutParameters(method),
            },
            Outcome = ToOutcome(result),
            OutcomeDetail = exceptionType == "Xunit.Sdk.TestTimeoutException" ? "Timeout" : null,
            Duration = duration,
            Failure = CreateFailure(exceptionType, message, stackTrace),
            Output = JoinOutput(output, stdErr: null),
        };
    }

    /// <summary>The path may come from another operating system.</summary>
    private static string? FileName(string? path)
    {
        if (path is null)
        {
            return null;
        }

        var separator = path.AsSpan().LastIndexOfAny(PathSeparators);
        return path[(separator + 1)..];
    }

    private static TestOutcome ToOutcome(string result) =>
        result switch
        {
            "Pass" => TestOutcome.Passed,
            "Fail" => TestOutcome.Failed,
            "Skip" => TestOutcome.Skipped,
            "NotRun" => TestOutcome.NotRun,
            _ => throw new InvalidDataException($"Unknown xUnit result '{result}'."),
        };

    private static int CounterOf(string result) =>
        result switch
        {
            "Pass" => Passed,
            "Fail" => Failed,
            "Skip" => Skipped,
            "NotRun" => NotRun,
            _ => throw new InvalidDataException($"Unknown xUnit result '{result}'."),
        };

    private static void EnsureCount(int? declared, int actual, string name)
    {
        if (declared is not null && declared != actual)
        {
            throw new InvalidDataException(
                $"xUnit XML report declares {declared} {name} but contains {actual}."
            );
        }
    }
}
