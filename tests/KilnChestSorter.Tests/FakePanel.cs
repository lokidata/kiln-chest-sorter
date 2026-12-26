using System.Text.Json.Nodes;
using Kilnwarden.Api;

namespace KilnChestSorter.Tests;

/// <summary>A Kilnwarden that keeps what a mod registers, and checks permissions as the panel does.</summary>
internal sealed class FakePanel : IWebAdmin, IWebAdminExtension, IWebAdminModule
{
    private readonly Dictionary<string, (ActionDefinition Definition, ActionHandler Handler)> _actions = [];
    private readonly Dictionary<string, (QueryDefinition Definition, QueryHandler Handler)> _queries = [];

    public ModuleDefinition Module { get; private set; } = null!;
    public CustomPage Page { get; private set; } = null!;
    public List<string> Published { get; } = [];
    public bool Disposed { get; private set; }
    public string Version => "0.3.6";
    public string ApiVersion => "1.0.0";
    public string ModId => "kiln-chest-sorter";
    public string Id => Module.Id;
    public bool Enabled => true;

    public IWebAdminExtension Attach(string modId) => this;

    public IWebAdminModule RegisterModule(ModuleDefinition module)
    {
        Module = module;
        return this;
    }

    public void AddAction(ActionDefinition action, ActionHandler handler) => _actions.Add(action.Name, (action, handler));
    public void AddQuery(QueryDefinition query, QueryHandler handler) => _queries.Add(query.Name, (query, handler));
    public void AddPage(PageDefinition page) => Page = (CustomPage)page;
    public void AddWidget(WidgetDefinition widget) => throw new NotSupportedException();
    public void Publish(string topic, JsonObject? payload) => Published.Add(topic);
    public IWebAdminSettings<T> Settings<T>() where T : class, new() => throw new NotSupportedException();
    public void Dispose() => Disposed = true;

    public async Task<JsonNode?> Call(WebAdminRole role, string action, JsonObject args)
    {
        var (definition, handler) = _actions[action];
        return await handler(new ActionContext { Module = Id, Action = action, Args = args, User = User(role, definition.Permission) });
    }

    public async Task<JsonNode?> Query(WebAdminRole role, string query, params (string Key, string Value)[] parameters)
    {
        var (definition, handler) = _queries[query];
        return await handler(new QueryContext
        {
            Module = Id, Query = query, Parameters = parameters.ToDictionary(p => p.Key, p => p.Value), User = User(role, definition.Permission),
        });
    }

    private WebAdminUser User(WebAdminRole role, string needed)
    {
        var user = new WebAdminUser("1", "Ada", name => role >= Module.Permissions.Single(p => p.Name == name).DefaultRole);
        return user.Has(needed) ? user : throw new WebAdminRefusal(403, "forbidden", needed);
    }
}
