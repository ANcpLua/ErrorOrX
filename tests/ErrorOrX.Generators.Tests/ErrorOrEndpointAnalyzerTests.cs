namespace ErrorOrX.Generators.Tests;

public class ErrorOrEndpointAnalyzerTests : AnalyzerTestBase<ErrorOrEndpointAnalyzer>
{
    private const string AttributesSource = """

                                            namespace ErrorOr
                                            {
                                                [System.AttributeUsage(System.AttributeTargets.Method)]
                                                public class GetAttribute : System.Attribute { public GetAttribute(string route) {} }

                                                [System.AttributeUsage(System.AttributeTargets.Method)]
                                                public class HeadAttribute : System.Attribute { public HeadAttribute(string route) {} }

                                                public struct ErrorOr<TValue> {}
                                            }
                                            """;

    [Fact]
    public Task NonStaticHandler_ReportsDiagnostic()
    {
        const string Source = """
                              using ErrorOr;

                              public class MyEndpoint
                              {
                                  [Get("/test")]
                                  public ErrorOr<string> {|EOE002:Get|}() => default;
                              }
                              """ + AttributesSource;

        return VerifyAsync(Source);
    }

    [Fact]
    public Task InvalidReturnType_ReportsDiagnostic()
    {
        const string Source = """
                              using ErrorOr;

                              public class MyEndpoint
                              {
                                  [Get("/test")]
                                  public static string {|EOE001:Get|}() => "ok";
                              }
                              """ + AttributesSource;

        return VerifyAsync(Source);
    }

    [Fact]
    public Task HeadAttribute_InvalidReturnType_ReportsDiagnostic()
    {
        const string Source = """
                              using ErrorOr;

                              public class MyEndpoint
                              {
                                  [Head("/health")]
                                  public static string {|EOE001:Check|}() => "ok";
                              }
                              """ + AttributesSource;

        return VerifyAsync(Source);
    }

    [Fact]
    public Task ForeignGetAttribute_DoesNotReportDiagnostic()
    {
        const string Source = """
                              namespace OtherFramework
                              {
                                  [System.AttributeUsage(System.AttributeTargets.Method)]
                                  public sealed class GetAttribute(string route) : System.Attribute
                                  {
                                      public string Route { get; } = route;
                                  }
                              }

                              public class ForeignClient
                              {
                                  [OtherFramework.Get("/external")]
                                  public string Fetch() => "ok";
                              }
                              """ + AttributesSource;

        return VerifyAsync(Source);
    }
}
