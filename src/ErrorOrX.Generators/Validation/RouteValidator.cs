using System.Collections.Frozen;
using System.Text.RegularExpressions;
using ANcpLua.Roslyn.Utilities.Models;
using ErrorOr.Analyzers;
using Microsoft.CodeAnalysis;

namespace ErrorOr.Generators;

/// <summary>
///     Validates route patterns and parameters at compile time.
///     Supports all ASP.NET Core Minimal API route constraints.
/// </summary>
/// <remarks>
///     Reference: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/routing#route-constraints
/// </remarks>
internal static class RouteValidator
{
    private static readonly Regex s_routeParameterRegex = new(
        @"(?<!\{)\{(?<star>\*)?(?<n>[a-zA-Z_][a-zA-Z0-9_]*)(?<constraints>(?::[a-zA-Z]+(?:\([^)]*\))?)*)(?<optional>\?)?\}(?!\})",
        RegexOptions.Compiled | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    private static readonly Regex s_individualConstraintRegex = new(
        @":(?<name>[a-zA-Z]+)(?:\((?<args>[^)]*)\))?",
        RegexOptions.Compiled | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     Maps route constraints to their expected CLR types.
    ///     Complete coverage of ASP.NET Core Minimal API route constraints.
    /// </summary>
    /// <remarks>
    ///     Format-only constraints are excluded as they don't constrain CLR type:
    ///     - regex(...), min(...), max(...), range(...), minlength(...), maxlength(...), length(...)
    ///     - required, nonfile
    ///     These format constraints accept string but validate format at runtime.
    /// </remarks>
    internal static readonly FrozenDictionary<string, string[]> s_constraintToTypes =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["int"] = ["System.Int32", "int"],
            ["long"] = ["System.Int64", "long"],
            ["short"] = ["System.Int16", "short"],
            ["byte"] = ["System.Byte", "byte"],
            ["sbyte"] = ["System.SByte", "sbyte"],
            ["uint"] = ["System.UInt32", "uint"],
            ["ulong"] = ["System.UInt64", "ulong"],
            ["ushort"] = ["System.UInt16", "ushort"],
            ["decimal"] = ["System.Decimal", "decimal"],
            ["double"] = ["System.Double", "double"],
            ["float"] = ["System.Single", "float"],
            ["bool"] = ["System.Boolean", "bool"],
            ["guid"] = ["System.Guid"],
            ["datetime"] = ["System.DateTime"],
            ["datetimeoffset"] = ["System.DateTimeOffset"],
            ["dateonly"] = ["System.DateOnly"],
            ["timeonly"] = ["System.TimeOnly"],
            ["timespan"] = ["System.TimeSpan"],
            ["alpha"] = ["System.String", "string"],
            ["minlength"] = ["System.String", "string"],
            ["maxlength"] = ["System.String", "string"],
            ["length"] = ["System.String", "string"],
            ["regex"] = ["System.String", "string"],
            ["required"] = ["System.String", "string"],
            ["file"] = ["System.String", "string"]
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Constraints that are format-only and should not trigger type mismatch warnings
    ///     when the parameter is any type that supports ToString().
    /// </summary>
    internal static readonly FrozenSet<string> s_formatOnlyConstraints =
        new[]
            {
                "min", "max", "range", "minlength", "maxlength", "length", "regex", "required", "nonfile"
            }
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Extracts route parameters with their constraints from a route pattern.
    /// </summary>
    public static ImmutableArray<RouteParameterInfo> ExtractRouteParameters(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return ImmutableArray<RouteParameterInfo>.Empty;

        var cleanPattern = pattern.Replace("{{", "").Replace("}}", "");

        var matches = s_routeParameterRegex.Matches(cleanPattern);
        if (matches.Count is 0) return ImmutableArray<RouteParameterInfo>.Empty;

        var builder = ImmutableArray.CreateBuilder<RouteParameterInfo>(matches.Count);

        foreach (Match match in matches)
        {
            var name = match.Groups["n"].Value;
            var constraintsRaw = match.Groups["constraints"].Value;
            var isOptional = match.Groups["optional"].Success;
            var isCatchAll = match.Groups["star"].Success;

            var constraintList = new List<string>();
            if (!string.IsNullOrEmpty(constraintsRaw))
            {
                var cMatches = s_individualConstraintRegex.Matches(constraintsRaw);
                foreach (Match cMatch in cMatches)
                    constraintList.Add(cMatch.Groups["name"].Value);
            }

            var primaryConstraint = constraintList.FirstOrDefault(static c => s_constraintToTypes.ContainsKey(c))
                                    ?? constraintList.FirstOrDefault();

            builder.Add(new RouteParameterInfo(name, primaryConstraint, isOptional, isCatchAll));
        }

        return builder.ToImmutable();
    }

    /// <summary>
    ///     Validates a route pattern and returns diagnostics for any issues.
    /// </summary>
    public static ImmutableArray<DiagnosticInfo> ValidatePattern(
        string pattern,
        IMethodSymbol method)
    {
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var location = method.Locations.FirstOrDefault() ?? Location.None;

        if (string.IsNullOrWhiteSpace(pattern))
        {
            diagnostics.Add(DiagnosticInfo.Create(
                Descriptors.InvalidRoutePattern,
                location,
                pattern,
                "Route pattern cannot be empty"));
            return diagnostics.ToImmutable();
        }

        var escapedStripped = pattern.Replace("{{", "").Replace("}}", "");
        if (escapedStripped.ContainsOrdinal("{}"))
        {
            diagnostics.Add(DiagnosticInfo.Create(
                Descriptors.InvalidRoutePattern,
                location,
                pattern,
                "Route contains empty parameter '{}'. Parameter names are required."));
        }

        var openCount = escapedStripped.Count(static c => c == '{');
        var closeCount = escapedStripped.Count(static c => c == '}');
        if (openCount != closeCount)
        {
            diagnostics.Add(DiagnosticInfo.Create(
                Descriptors.InvalidRoutePattern,
                location,
                pattern,
                $"Route has mismatched braces: {openCount} '{{' and {closeCount} '}}'"));
        }

        var routeParams = ExtractRouteParameters(pattern);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var param in routeParams)
        {
            if (!seen.Add(param.Name))
            {
                diagnostics.Add(DiagnosticInfo.Create(
                    Descriptors.InvalidRoutePattern,
                    location,
                    pattern,
                    $"Route contains duplicate parameter '{{{param.Name}}}'"));
            }
        }

        return diagnostics.ToImmutable();
    }

    /// <summary>
    ///     Validates that all route parameters are bound to method parameters.
    /// </summary>
    public static ImmutableArray<DiagnosticInfo> ValidateParameterBindings(
        string pattern,
        ImmutableArray<RouteParameterInfo> routeParams,
        ImmutableArray<RouteMethodParameterInfo> methodParams,
        IMethodSymbol method)
    {
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var location = method.Locations.FirstOrDefault() ?? Location.None;

        var boundRouteNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mp in methodParams)
        {
            if (mp.BoundRouteName is not null)
                boundRouteNames.Add(mp.BoundRouteName);
        }

        foreach (var rp in routeParams)
        {
            if (!boundRouteNames.Contains(rp.Name))
            {
                diagnostics.Add(DiagnosticInfo.Create(
                    Descriptors.RouteParameterNotBound,
                    location,
                    pattern,
                    rp.Name));
            }
        }

        return diagnostics.ToImmutable();
    }

    /// <summary>
    ///     Validates that route constraints match their bound method parameter types.
    /// </summary>
    public static ImmutableArray<DiagnosticInfo> ValidateConstraintTypes(
        ImmutableArray<RouteParameterInfo> routeParams,
        ImmutableArray<RouteMethodParameterInfo> methodParams,
        IMethodSymbol method)
    {
        var location = method.Locations.FirstOrDefault() ?? Location.None;

        // Detect duplicate route parameter bindings (EOE032) while building the lookup.
        var (methodParamsByRouteName, duplicateDiagnostics) =
            BuildRouteParameterLookupCore(methodParams, location, requireTypeFqn: true);
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>(duplicateDiagnostics.Length);
        diagnostics.AddRange(duplicateDiagnostics);

        foreach (var rp in routeParams)
        {
            if (ValidateRouteConstraint(rp, methodParamsByRouteName, location) is { } diagnostic)
                diagnostics.Add(diagnostic);
        }

        return diagnostics.ToImmutable();
    }

    /// <summary>
    ///     Builds a lookup dictionary of method parameters keyed by their bound route name.
    /// </summary>
    /// <param name="methodParams">The method parameters to index.</param>
    /// <param name="requireTypeFqn">If true, only include parameters with non-null TypeFqn.</param>
    /// <returns>Dictionary keyed by route name (case-insensitive).</returns>
    internal static Dictionary<string, RouteMethodParameterInfo> BuildRouteParameterLookup(
        ImmutableArray<RouteMethodParameterInfo> methodParams,
        bool requireTypeFqn = false)
    {
        return BuildRouteParameterLookupCore(methodParams, diagnosticLocation: null, requireTypeFqn).Lookup;
    }

    /// <summary>
    ///     Builds a lookup dictionary of method parameters keyed by their bound route name.
    ///     Returns EOE032 diagnostics when duplicate route parameter names are detected and a location is provided.
    /// </summary>
    private static (Dictionary<string, RouteMethodParameterInfo> Lookup, ImmutableArray<DiagnosticInfo> Diagnostics)
        BuildRouteParameterLookupCore(
            ImmutableArray<RouteMethodParameterInfo> methodParams,
            Location? diagnosticLocation,
            bool requireTypeFqn)
    {
        var lookup = new Dictionary<string, RouteMethodParameterInfo>(StringComparer.OrdinalIgnoreCase);
        ImmutableArray<DiagnosticInfo>.Builder? diagnostics = null;

        foreach (var param in methodParams)
        {
            if (requireTypeFqn && param.TypeFqn is null) continue;

            var routeName = param.BoundRouteName ?? param.Name;

            // First parameter wins for deterministic behavior
            if (lookup.TryGetValue(routeName, out var existingParam))
            {
                if (diagnosticLocation is not null)
                {
                    diagnostics ??= ImmutableArray.CreateBuilder<DiagnosticInfo>();
                    diagnostics.Add(DiagnosticInfo.Create(
                        Descriptors.DuplicateRouteParameterBinding,
                        diagnosticLocation,
                        routeName,
                        existingParam.Name,
                        param.Name));
                }
            }
            else
            {
                lookup[routeName] = param;
            }
        }

        return (lookup, diagnostics?.ToImmutable() ?? ImmutableArray<DiagnosticInfo>.Empty);
    }

    private static DiagnosticInfo? ValidateRouteConstraint(
        RouteParameterInfo routeParam,
        IReadOnlyDictionary<string, RouteMethodParameterInfo> methodParamsByRouteName,
        Location location)
    {
        if (!TryGetConstraintContext(routeParam, methodParamsByRouteName, out var methodParam, out var typeFqn,
                out var constraint))
        {
            return null;
        }

        if (s_formatOnlyConstraints.Contains(constraint)) return null;

        if (routeParam.IsCatchAll)
            return CreateCatchAllMismatch(routeParam, methodParam, typeFqn, location);

        if (!s_constraintToTypes.TryGetValue(constraint, out var expectedTypes))
            return null; // Unknown constraint - skip validation (could be custom)

        var actualTypeFqn = typeFqn.UnwrapNullable(routeParam.IsOptional || methodParam.IsNullable);
        if (MatchesExpectedType(actualTypeFqn, expectedTypes)) return null;

        return DiagnosticInfo.Create(
            Descriptors.RouteConstraintTypeMismatch,
            location,
            routeParam.Name,
            constraint,
            expectedTypes[0],
            methodParam.Name,
            typeFqn.NormalizeTypeName());
    }

    private static bool TryGetConstraintContext(
        RouteParameterInfo routeParam,
        IReadOnlyDictionary<string, RouteMethodParameterInfo> methodParamsByRouteName,
        out RouteMethodParameterInfo methodParam,
        out string typeFqn,
        out string constraint)
    {
        methodParam = default;
        typeFqn = string.Empty;
        constraint = string.Empty;

        if (routeParam.Constraint is null) return false;

        if (!methodParamsByRouteName.TryGetValue(routeParam.Name, out var mp)) return false;

        if (mp.TypeFqn is null) return false;

        methodParam = mp;
        typeFqn = mp.TypeFqn;
        constraint = routeParam.Constraint;
        return true;
    }

    private static DiagnosticInfo? CreateCatchAllMismatch(
        RouteParameterInfo routeParam,
        RouteMethodParameterInfo methodParam,
        string typeFqn,
        Location location)
    {
        if (typeFqn.IsStringType()) return null;

        return DiagnosticInfo.Create(
            Descriptors.RouteConstraintTypeMismatch,
            location,
            routeParam.Name,
            "*",
            "string",
            methodParam.Name,
            typeFqn.NormalizeTypeName());
    }

    private static bool MatchesExpectedType(string actualTypeFqn, IEnumerable<string> expectedTypes)
    {
        var normalizedActual = actualTypeFqn.NormalizeTypeName();

        foreach (var expected in expectedTypes)
        {
            if (string.Equals(normalizedActual, expected, StringComparison.Ordinal)) return true;

            if (normalizedActual.EndsWithOrdinal("." + expected)) return true;

            var aliasedActual = normalizedActual.GetCSharpKeyword();
            if (aliasedActual is not null && string.Equals(aliasedActual, expected, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Detects duplicate routes across all registered endpoints.
    /// </summary>
    public static ImmutableArray<Diagnostic> DetectDuplicateRoutes(ImmutableArray<EndpointDescriptor> endpoints)
    {
        if (endpoints.IsDefaultOrEmpty || endpoints.Length < 2) return ImmutableArray<Diagnostic>.Empty;

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var routeMap = new Dictionary<string, EndpointDescriptor>(StringComparer.OrdinalIgnoreCase);

        foreach (var ep in endpoints)
        {
            var effectivePattern = GetEffectivePattern(in ep);
            var routeKey = CanonicalizeRoute(ep.HttpMethod, effectivePattern);
            var versionKeys = GetVersionKeys(ep.Versioning);

            EndpointDescriptor? colliding = null;
            foreach (var versionKey in versionKeys)
            {
                var compositeKey = routeKey + "|" + versionKey;
                if (routeMap.TryGetValue(compositeKey, out var existing))
                {
                    colliding ??= existing;
                }
                else
                {
                    routeMap[compositeKey] = ep;
                }
            }

            if (colliding is { } existingEndpoint)
            {
                var reportedPattern = ep.RouteGroup.HasRouteGroup ? effectivePattern : ep.Pattern;
                diagnostics.Add(Diagnostic.Create(
                    Descriptors.DuplicateRoute,
                    ep.HandlerLocation.ToLocationOrNone(),
                    ep.HttpMethod.ToUpperInvariant(),
                    reportedPattern,
                    existingEndpoint.HandlerContainingTypeFqn.ExtractShortTypeName(),
                    existingEndpoint.HandlerMethodName));
            }
        }

        return diagnostics.ToImmutable();
    }

    private static string GetEffectivePattern(in EndpointDescriptor ep)
    {
        if (!ep.RouteGroup.HasRouteGroup || ep.RouteGroup.GroupPath is not { } groupPath)
            return ep.Pattern;

        var group = groupPath.Trim('/');
        var relative = GroupAggregator.GetRelativePattern(in ep).Trim('/');

        if (group.Length == 0)
            return relative.Length == 0 ? "/" : "/" + relative;

        return relative.Length == 0 ? "/" + group : "/" + group + "/" + relative;
    }

    private static List<string> GetVersionKeys(in VersioningInfo versioning)
    {
        if (!versioning.HasVersioning)
            return ["unversioned"];

        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (versioning.IsVersionNeutral && seen.Add("neutral"))
            keys.Add("neutral");

        foreach (var v in versioning.EffectiveVersions.AsImmutableArray())
        {
            var minor = v.MinorVersion ?? 0;
            var status = string.IsNullOrEmpty(v.Status) ? "" : "-" + v.Status;
            var key = $"v:{v.MajorVersion}.{minor}{status}";
            if (seen.Add(key))
                keys.Add(key);
        }

        if (keys.Count == 0)
            keys.Add("unversioned");

        return keys;
    }

    /// <summary>
    ///     Canonicalizes a route for duplicate detection.
    ///     Matches ASP.NET Core logic: method + segment structure + constraint types + catch-all.
    /// </summary>
    private static string CanonicalizeRoute(string httpMethod, string pattern)
    {
        var method = httpMethod.ToUpperInvariant();

        var p = pattern.Trim();
        if (!p.StartsWithOrdinal("/")) p = "/" + p;

        if (p.Length > 1 && p.EndsWithOrdinal("/")) p = p[..^1];

        var segments = p.Split(['/'], StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>(segments.Length + 1)
        {
            method
        };

        foreach (var segment in segments)
        {
            var cleanSegment = segment.Replace("{{", "").Replace("}}", "").ToLowerInvariant();
            var canonicalSegment = s_routeParameterRegex.Replace(cleanSegment, static match =>
            {
                var isCatchAll = match.Groups["star"].Success;
                var constraintsRaw = match.Groups["constraints"].Value;

                var cList = new List<string>();
                if (!string.IsNullOrEmpty(constraintsRaw))
                {
                    var cMatches = s_individualConstraintRegex.Matches(constraintsRaw);
                    foreach (Match cm in cMatches)
                    {
                        var cName = cm.Groups["name"].Value.ToLowerInvariant();
                        if (s_constraintToTypes.ContainsKey(cName)) cList.Add(cName);
                    }
                }

                cList.Sort(StringComparer.Ordinal);

                var marker = isCatchAll ? "{**}" : "{?}";
                var constraints = cList.Count > 0 ? ":" + string.Join(":", cList) : "";
                return marker + constraints;
            });

            result.Add(canonicalSegment);
        }

        return string.Join("/", result);
    }
}
