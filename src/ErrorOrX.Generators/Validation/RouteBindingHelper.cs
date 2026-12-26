using ANcpLua.Roslyn.Utilities.Models;
using Microsoft.CodeAnalysis;

namespace ErrorOr.Generators;

internal static class RouteBindingHelper
{
    public static DiagnosticFlow<RouteBindingAnalysis> BindRouteParameters(
        IMethodSymbol method,
        ImmutableHashSet<string> routeParameters,
        HttpVerb httpVerb)
    {
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var bindingResult = ErrorOrEndpointGenerator.BindParameters(
            method,
            routeParameters,
            diagnostics,
            httpVerb);

        if (!bindingResult.IsValid)
            return DiagnosticFlow.Fail<RouteBindingAnalysis>(diagnostics.ToImmutable().AsEquatableArray());

        var routeParametersInfo = ExtractRouteMethodParameters(bindingResult.Parameters.AsImmutableArray());
        var analysis = new RouteBindingAnalysis(
            bindingResult.Parameters,
            routeParametersInfo);

        var flow = DiagnosticFlow.Ok(analysis);
        foreach (var diagnostic in diagnostics)
            flow = flow.Warn(diagnostic);

        return flow;
    }

    private static EquatableArray<RouteMethodParameterInfo> ExtractRouteMethodParameters(
        ImmutableArray<EndpointParameter> parameters)
    {
        if (parameters.IsDefaultOrEmpty)
            return new EquatableArray<RouteMethodParameterInfo>(ImmutableArray<RouteMethodParameterInfo>.Empty);

        var builder = ImmutableArray.CreateBuilder<RouteMethodParameterInfo>();
        var stack = new Stack<EndpointParameter>(parameters.Length);
        for (var i = parameters.Length - 1; i >= 0; i--)
            stack.Push(parameters[i]);

        while (stack.Count > 0)
        {
            var parameter = stack.Pop();
            if (parameter.Source == ParameterSource.Route)
            {
                builder.Add(new RouteMethodParameterInfo(
                    parameter.Name,
                    parameter.KeyName ?? parameter.Name,
                    parameter.TypeFqn,
                    parameter.IsNullable));
            }

            // [AsParameters] init-bound properties can also carry route bindings ([FromRoute] on a property).
            // Push InitProperties before Children so Children are popped and visited first (pre-order).
            if (!parameter.InitProperties.IsDefaultOrEmpty)
            {
                var initProperties = parameter.InitProperties.AsImmutableArray();
                for (var i = initProperties.Length - 1; i >= 0; i--)
                    stack.Push(initProperties[i]);
            }

            if (!parameter.Children.IsDefaultOrEmpty)
            {
                var children = parameter.Children.AsImmutableArray();
                for (var i = children.Length - 1; i >= 0; i--)
                    stack.Push(children[i]);
            }
        }

        return new EquatableArray<RouteMethodParameterInfo>(builder.ToImmutable());
    }
}
