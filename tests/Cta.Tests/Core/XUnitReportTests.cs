using Cta.Contracts;
using Cta.Core;

namespace Cta.Tests.Core;

public sealed class XUnitReportTests : IDisposable
{
    private const string V2 = "xunit2-console.xml";
    private const string V3 = "xunit3-console.xml";
    private const string Logger = "xunit-v2.xml";

    private readonly string _directory = Directory.CreateTempSubdirectory("cta-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    // @relation(CTA-PARSE-011, scope=range_start)
    [Theory]
    [InlineData(V2, 13, 7, 5, 1, 0)]
    [InlineData(V3, 15, 7, 5, 2, 1)]
    [InlineData(Logger, 10, 6, 3, 1, 0)]
    public void Sample_report_is_read_completely(
        string sample,
        int total,
        int passed,
        int failed,
        int skipped,
        int notRun
    )
    {
        var results = Read(sample);

        Assert.Equal(total, results.Count);
        Assert.Equal(passed, results.Count(r => r.Outcome == TestOutcome.Passed));
        Assert.Equal(failed, results.Count(r => r.Outcome == TestOutcome.Failed));
        Assert.Equal(skipped, results.Count(r => r.Outcome == TestOutcome.Skipped));
        Assert.Equal(notRun, results.Count(r => r.Outcome == TestOutcome.NotRun));
    }

    [Theory]
    [InlineData(V2)]
    [InlineData(V3)]
    [InlineData(Logger)]
    public void Same_test_has_the_same_full_name_in_every_report(string sample)
    {
        var names = Read(sample).Select(r => r.TestCase.FullName).ToHashSet();

        Assert.Contains("Sample.Tests.CalculatorTests.Param(x: 1)", names);
        Assert.Contains("Sample.Tests.DuplicateNames.SameDisplay(value: same)", names);
    }

    [Fact]
    public void Class_and_method_are_kept_without_parameters()
    {
        var result = Assert.Single(
            Read(Logger),
            r => r.TestCase.FullName == "Sample.Tests.CalculatorTests.Param(x: 1)"
        );

        Assert.Equal("Sample.Tests.CalculatorTests", result.TestCase.ClassName);
        Assert.Equal("Param", result.TestCase.MethodName);
    }

    [Theory]
    [InlineData(V2, "x2.DLL")]
    [InlineData(V3, "x3.dll")]
    public void Assembly_is_the_file_name_only(string sample, string assembly)
    {
        Assert.All(Read(sample), r => Assert.Equal(assembly, r.TestCase.AssemblyName));
    }

    [Fact]
    public void Same_test_gives_the_same_result_as_in_trx()
    {
        var results = Read(V3).ToLookup(r => r.TestCase.FullName);
        var trx = TrxReport.Open(SamplePath("xunit.trx")).ReadResults().ToList();

        Assert.All(trx, r => Assert.Equal(r.Outcome, results[r.TestCase.FullName].First().Outcome));
        var throws = trx.Single(r => r.TestCase.MethodName == "Throws");
        Assert.Equal(
            throws.Failure?.Signature,
            results[throws.TestCase.FullName].Single().Failure?.Signature
        );
    }

    [Theory]
    [InlineData("Throws", "System.InvalidOperationException", "boom <&> 42")]
    [InlineData("Fails", "Xunit.Sdk.EqualException", "Values differ")]
    public void Failure_keeps_exception_message_and_stack_trace(
        string method,
        string exceptionType,
        string message
    )
    {
        var failure = Read(V3).Single(r => r.TestCase.MethodName == method).Failure;

        Assert.NotNull(failure);
        Assert.Equal(exceptionType, failure.ExceptionType);
        Assert.Contains(message, failure.Message, StringComparison.Ordinal);
        Assert.Contains(method, failure.StackTrace, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(V2, "Skipped", "not today")]
    [InlineData(V3, "Dynamic", "skipped at runtime")]
    public void Skip_reason_is_kept(string sample, string method, string reason)
    {
        var result = Read(sample).Single(r => r.TestCase.MethodName == method);

        Assert.Equal(TestOutcome.Skipped, result.Outcome);
        Assert.Equal(reason, result.Failure?.Message);
    }

    [Theory]
    [InlineData(V2, "Passes", "hello output")]
    [InlineData(V3, "Writes", "helper line")]
    [InlineData(Logger, "Passes", "hello output")]
    public void Output_of_the_test_is_kept(string sample, string method, string text)
    {
        var result = Read(sample).Single(r => r.TestCase.MethodName == method);

        Assert.Contains(text, result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(V2)]
    [InlineData(V3)]
    public void Timeout_is_kept_as_detail(string sample)
    {
        var result = Read(sample).Single(r => r.TestCase.MethodName == "TimesOut");

        Assert.Equal(TestOutcome.Failed, result.Outcome);
        Assert.Equal("Timeout", result.OutcomeDetail);
    }

    [Fact]
    public void Ordinary_failure_has_no_detail()
    {
        var result = Read(V3).Single(r => r.TestCase.MethodName == "Fails");

        Assert.Null(result.OutcomeDetail);
    }

    [Fact]
    public void Failed_cleanup_changes_no_verdict()
    {
        var result = Read(V2).Single(r => r.TestCase.MethodName == "Runs");

        Assert.Equal(TestOutcome.Passed, result.Outcome);
    }

    [Theory]
    [InlineData(V2, false)]
    [InlineData(Logger, false)]
    [InlineData(V3, true)]
    public void Start_is_known_only_with_a_time_zone(string sample, bool known)
    {
        Assert.Equal(known, XUnitReport.Open(SamplePath(sample)).Started is not null);
    }

    // @relation(CTA-PARSE-011, scope=range_end)

    // @relation(CTA-PARSE-012, scope=range_start)
    [Theory]
    [InlineData(
        """<assemblies><assembly total="2"><collection><test name="a" result="Pass" /></collection></assembly></assemblies>"""
    )]
    [InlineData(
        """<assemblies><assembly><collection><test name="a" result="Pass" /></collection></assembly></assemblies>"""
    )]
    [InlineData(
        """<assemblies><assembly total="1"><collection><test name="a" result="Maybe" /></collection></assembly></assemblies>"""
    )]
    [InlineData(
        """<assemblies><assembly total="1"><collection><test result="Pass" /></collection></assembly></assemblies>"""
    )]
    [InlineData(
        """<assemblies><assembly total="1"><collection><test name="a" result="Pass" time="x" /></collection></assembly></assemblies>"""
    )]
    [InlineData(
        """<assemblies><assembly total="0"><errors><error type="fatal" /></errors></assembly></assemblies>"""
    )]
    public void Incomplete_or_invalid_report_is_refused(string xml)
    {
        var report = XUnitReport.Open(Write(xml));

        Assert.Throws<InvalidDataException>(() => report.ReadResults().ToList());
    }

    [Theory]
    [InlineData("passed", "Pass")]
    [InlineData("failed", "Fail")]
    [InlineData("skipped", "Skip")]
    [InlineData("not-run", "NotRun")]
    public void Declared_number_by_result_is_checked(string attribute, string result)
    {
        var matching = Write(
            $"""<assemblies><assembly total="1" {attribute}="1"><test name="a" result="{result}" /></assembly></assemblies>""",
            "matching.xml"
        );
        var lying = Write(
            $"""<assemblies><assembly total="1" {attribute}="0"><test name="a" result="{result}" /></assembly></assemblies>""",
            "lying.xml"
        );

        Assert.Single(XUnitReport.Open(matching).ReadResults());
        Assert.Throws<InvalidDataException>(() => XUnitReport.Open(lying).ReadResults().ToList());
    }

    [Fact]
    public void Numbers_of_all_assemblies_are_summed()
    {
        var path = Write(
            """
            <assemblies>
              <assembly total="1" passed="1"><test name="a" result="Pass" /></assembly>
              <assembly total="1" passed="1"><test name="b" result="Pass" /></assembly>
            </assemblies>
            """
        );

        Assert.Equal(2, XUnitReport.Open(path).ReadResults().Count());
    }

    [Fact]
    public void File_that_is_not_an_xunit_report_is_refused()
    {
        var path = Write("<testsuites />");

        Assert.Throws<InvalidDataException>(() => XUnitReport.Open(path));
    }

    // @relation(CTA-PARSE-012, scope=range_end)

    private static List<TestResult> Read(string sample) =>
        XUnitReport.Open(SamplePath(sample)).ReadResults().ToList();

    private static string SamplePath(string sample) =>
        Path.Combine(AppContext.BaseDirectory, "Samples", sample);

    private string Write(string xml, string fileName = "report.xml")
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, xml);
        return path;
    }
}
