using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MDMS.API.RequestHandling;

// Use MVC's published contract so a misspelled filter cannot silently broaden a result.
public sealed class QueryParameterFilter(IApiDescriptionGroupCollectionProvider explorer) : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        var query = context.HttpContext.Request.Query;
        if (query.Count == 0) return;

        var action = explorer.ApiDescriptionGroups.Items.SelectMany(g => g.Items)
            .FirstOrDefault(a => a.ActionDescriptor.Id == context.ActionDescriptor.Id);
        if (action is null) return;
        var accepted = action.ParameterDescriptions.Where(p => p.Source == BindingSource.Query)
            .Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in query)
        {
            if (!accepted.Contains(parameter.Key))
                context.ModelState.AddModelError(parameter.Key, "Unknown query parameter.");
            else if (parameter.Value.Count != 1)
                context.ModelState.AddModelError(parameter.Key, "Supply one value for this parameter.");
        }
        if (!context.ModelState.IsValid)
            context.Result = ((ControllerBase)context.Controller).ValidationProblem(context.ModelState);
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}
