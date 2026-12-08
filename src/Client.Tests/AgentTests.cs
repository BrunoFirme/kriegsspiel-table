using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using KTable.Client.Agent;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;
using KTable.Server;

namespace KTable.Client.Tests;

public class McpTests
{
    static Mcp Echo() => new(new[]
    {
        new AgentTool("echo", "says it back", Args.Schema(new Arg("text", "string", "what to say", true)), a => Task.FromResult(new ToolResult("said " + a.Str("text")))),
        new AgentTool("boom", "fails", Args.Schema(), _ => throw new InvalidOperationException("broken")),
        new AgentTool("snapshot", "a picture", Args.Schema(), _ => Task.FromResult(new ToolResult("here", false, new[] { new byte[] { 137, 80, 78, 71 } }))),
        new AgentTool("make_unit", "makes, with a picture", Args.Schema(), _ => Task.FromResult(new ToolResult("made", false, new[] { new byte[] { 137, 80, 78, 71 } }))),
    }, "1.0", "for tests", new[]
    {
        new AgentPrompt("make-unit", "a unit", new[] { new Arg("unit", "string", "the unit", true) }, a => "make " + a["unit"]),
    });

    static JsonNode Parse(string? s) => JsonNode.Parse(s!)!;

    [Fact]
    public async Task Initialize_answers_the_asked_version_when_known_and_the_latest_otherwise()
    {
        var mcp = Echo();
        var known = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26"}}"""));
        Assert.Equal("2025-03-26", (string?)known["result"]!["protocolVersion"]);
        Assert.Equal("kriegsspiel-table", (string?)known["result"]!["serverInfo"]!["name"]);
        var unknown = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":"a","method":"initialize","params":{"protocolVersion":"1999-01-01"}}"""));
        Assert.Equal(Mcp.Latest, (string?)unknown["result"]!["protocolVersion"]);
        Assert.Equal("a", (string?)unknown["id"]);
    }

    [Fact]
    public async Task Tools_are_listed_with_their_schemas_and_called_by_name()
    {
        var mcp = Echo();
        var list = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}"""));
        Assert.Equal("echo", (string?)list["result"]!["tools"]![0]!["name"]);
        Assert.Equal("text", (string?)list["result"]!["tools"]![0]!["inputSchema"]!["required"]![0]);
        var call = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"echo","arguments":{"text":"hi"}}}"""));
        Assert.Equal("said hi", (string?)call["result"]!["content"]![0]!["text"]);
        Assert.False((bool)call["result"]!["isError"]!);
    }

    [Fact]
    public async Task Recipes_are_listed_and_filled_in_with_what_was_given()
    {
        var mcp = Echo();
        var init = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize"}"""));
        Assert.NotNull(init["result"]!["capabilities"]!["prompts"]);
        var list = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":2,"method":"prompts/list"}"""));
        Assert.Equal(("make-unit", "unit", true), ((string?)list["result"]!["prompts"]![0]!["name"], (string?)list["result"]!["prompts"]![0]!["arguments"]![0]!["name"], (bool)list["result"]!["prompts"]![0]!["arguments"]![0]!["required"]!));
        var got = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":3,"method":"prompts/get","params":{"name":"make-unit","arguments":{"unit":"hussars"}}}"""));
        Assert.Equal(("user", "make hussars"), ((string?)got["result"]!["messages"]![0]!["role"], (string?)got["result"]!["messages"]![0]!["content"]!["text"]));
        var missing = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":4,"method":"prompts/get","params":{"name":"make-unit"}}"""));
        Assert.Equal(-32602, (int)missing["error"]!["code"]!);
    }

    [Fact]
    public async Task A_picture_comes_back_as_image_content_after_the_text()
    {
        var r = Parse(await Echo().Handle("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"snapshot"}}"""));
        var content = r["result"]!["content"]!.AsArray();
        Assert.Equal(("text", "image", "image/png"), ((string?)content[0]!["type"], (string?)content[1]!["type"], (string?)content[1]!["mimeType"]));
        Assert.Equal(Convert.ToBase64String(new byte[] { 137, 80, 78, 71 }), (string?)content[1]!["data"]);
    }

    [Fact]
    public async Task A_failing_tool_is_an_error_result_and_an_unknown_one_a_protocol_error()
    {
        var mcp = Echo();
        var boom = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"boom"}}"""));
        Assert.True((bool)boom["result"]!["isError"]!);
        Assert.Contains("broken", (string?)boom["result"]!["content"]![0]!["text"]);
        var none = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"nope"}}"""));
        Assert.Equal(-32602, (int)none["error"]!["code"]!);
        var method = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":6,"method":"resources/list"}"""));
        Assert.Equal(-32601, (int)method["error"]!["code"]!);
    }

    [Fact]
    public async Task A_tool_that_makes_something_answers_in_words_and_look_adds_its_picture()
    {
        var mcp = Echo();
        async Task<int> Pictures(string tool, string args) => Parse(await mcp.Handle(CallOf(tool, args)))["result"]!["content"]!.AsArray().Count(c => (string?)c!["type"] == "image");
        Assert.Equal(0, await Pictures("make_unit", "{}"));
        Assert.Equal(0, await Pictures("make_unit", """{"look":false}"""));
        Assert.Equal(1, await Pictures("make_unit", """{"look":true}"""));
        Assert.Equal(1, await Pictures("snapshot", "{}"));
        Assert.Equal(1, await Pictures(Mcp.BatchName, """{"calls":[{"tool":"make_unit"},{"tool":"make_unit","arguments":{"look":true}}]}"""));
        var tools = Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}"""))["result"]!["tools"]!.AsArray();
        JsonNode? Look(string name) => tools.First(t => (string?)t!["name"] == name)!["inputSchema"]!["properties"]![ToolEffects.Look];
        Assert.Equal("boolean", (string?)Look("make_unit")!["type"]);
        Assert.Null(Look("echo"));
        Assert.Null(Look("snapshot"));
    }

    [Fact]
    public async Task One_call_is_one_stretch_of_work_however_many_steps_its_batch_holds()
    {
        var mcp = Echo();
        var marks = new List<string>();
        mcp.Began = () => marks.Add("began");
        mcp.Ended = () => marks.Add("ended");
        await Batch(mcp, """{"calls":[{"tool":"echo","arguments":{"text":"one"}},{"tool":"boom"},{"tool":"echo","arguments":{"text":"two"}}]}""");
        Assert.Equal(new[] { "began", "ended" }, marks);
        await mcp.Handle(CallOf("boom"));
        Assert.Equal(new[] { "began", "ended", "began", "ended" }, marks);
    }

    static async Task<JsonNode> Batch(Mcp mcp, string args) => Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":8,"method":"tools/call","params":{"name":"batch","arguments":""" + args + "}}"));

    [Fact]
    public async Task A_batch_runs_its_steps_in_order_and_answers_with_every_answer_and_picture()
    {
        var r = await Batch(Echo(), """{"calls":[{"tool":"echo","arguments":{"text":"one"}},{"tool":"snapshot"},{"tool":"echo","arguments":{"text":"two"}}]}""");
        var content = r["result"]!["content"]!.AsArray();
        var text = (string?)content[0]!["text"] ?? "";
        Assert.False((bool)r["result"]!["isError"]!);
        Assert.True(text.IndexOf("1. echo: said one", StringComparison.Ordinal) < text.IndexOf("2. snapshot: here", StringComparison.Ordinal));
        Assert.Contains("3. echo: said two", text);
        Assert.Equal(2, content.Count);
        Assert.Equal("image", (string?)content[1]!["type"]);
    }

    [Fact]
    public async Task A_batch_stops_at_the_first_failing_step_unless_told_to_keep_going()
    {
        var mcp = Echo();
        const string Steps = """[{"tool":"echo","arguments":{"text":"a"}},{"tool":"boom"},{"tool":"nope"},{"tool":"batch","arguments":{"calls":[]}},{"tool":"echo","arguments":{"text":"z"}}]""";
        var stopped = await Batch(mcp, """{"calls":""" + Steps + "}");
        var text = (string?)stopped["result"]!["content"]![0]!["text"] ?? "";
        Assert.True((bool)stopped["result"]!["isError"]!);
        Assert.Contains("2. boom (failed): boom failed: broken", text);
        Assert.Contains("steps 3 to 5 were not run", text);
        Assert.DoesNotContain("said z", text);
        var all = (string?)(await Batch(mcp, """{"calls":""" + Steps + ""","keep_going":true}"""))["result"]!["content"]![0]!["text"] ?? "";
        Assert.Contains("3. nope (failed): No such tool: nope", all);
        Assert.Contains("4. batch (failed): A batch does not hold another batch.", all);
        Assert.Contains("5. echo: said z", all);
        Assert.True((bool)(await Batch(mcp, """{"calls":[]}"""))["result"]!["isError"]!);
    }

    [Fact]
    public async Task Notifications_get_no_answer_and_bad_json_a_parse_error()
    {
        var mcp = Echo();
        Assert.Null(await mcp.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Equal(-32700, (int)Parse(await mcp.Handle("{nope"))["error"]!["code"]!);
        Assert.Equal(-32600, (int)Parse(await mcp.Handle("[]"))["error"]!["code"]!);
    }

    const string Meta = """ "_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientCapabilities":{}} """;

    internal static string Stateless(string method, string more = "") => "{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"" + method + "\",\"params\":{" + Meta + more + "}}";

    [Fact]
    public async Task A_request_that_states_its_version_is_answered_with_no_handshake_and_a_stamped_result()
    {
        var mcp = Echo();
        var list = Parse(await mcp.Handle(Stateless("tools/list")))["result"]!;
        Assert.Equal("complete", (string?)list["resultType"]);
        Assert.Equal(Mcp.ListsFreshMs, (int)list["ttlMs"]!);
        Assert.Equal("public", (string?)list["cacheScope"]);
        Assert.Equal("1.0", (string?)list["_meta"]![Mcp.ServerKey]!["version"]);
        Assert.Equal(6, list["tools"]!.AsArray().Count);
        var call = Parse(await mcp.Handle(Stateless("tools/call", ""","name":"echo","arguments":{"text":"hi"}""")))["result"]!;
        Assert.Equal(("complete", "said hi"), ((string?)call["resultType"], (string?)call["content"]![0]!["text"]));
        Assert.Null(call["ttlMs"]);
        var prompts = Parse(await mcp.Handle(Stateless("prompts/list")))["result"]!;
        Assert.Equal(("complete", "public"), ((string?)prompts["resultType"], (string?)prompts["cacheScope"]));
        Assert.Equal(Mcp.NoSuchMethod, (int)Parse(await mcp.Handle(Stateless("initialize")))["error"]!["code"]!);
        Assert.Equal(Mcp.NoSuchMethod, (int)Parse(await mcp.Handle(Stateless("ping")))["error"]!["code"]!);
    }

    [Fact]
    public async Task A_handshake_client_gets_the_answers_it_always_got()
    {
        var list = Parse(await Echo().Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}"""))["result"]!.AsObject();
        Assert.Equal(new[] { "tools" }, list.Select(kv => kv.Key));
        var newest = Parse(await Echo().Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2026-07-28"}}"""));
        Assert.Equal("2025-11-25", (string?)newest["result"]!["protocolVersion"]);
    }

    [Fact]
    public async Task Discover_names_every_version_the_capabilities_and_the_server()
    {
        foreach (var body in new[] { Stateless(Mcp.Discover), """{"jsonrpc":"2.0","id":1,"method":"server/discover"}""" })
        {
            var found = Parse(await Echo().Handle(body))["result"]!;
            Assert.Equal(new[] { "2026-07-28", "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" }, found["supportedVersions"]!.AsArray().Select(v => (string?)v));
            Assert.False((bool)found["capabilities"]!["tools"]!["listChanged"]!);
            Assert.Equal(("complete", "for tests", "public"), ((string?)found["resultType"], (string?)found["instructions"], (string?)found["cacheScope"]));
            Assert.Equal("kriegsspiel-table", (string?)found["_meta"]![Mcp.ServerKey]!["name"]);
        }
    }

    [Fact]
    public async Task A_version_it_does_not_speak_and_a_missing_capabilities_field_are_refused()
    {
        var mcp = Echo();
        var old = await mcp.Answer("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"1900-01-01","io.modelcontextprotocol/clientCapabilities":{}}}}""");
        var error = Parse(old.Json)["error"]!;
        Assert.Equal((Reply.Refused, Mcp.UnsupportedVersion, "1900-01-01"), (old.Status, (int)error["code"]!, (string?)error["data"]!["requested"]));
        Assert.Contains("2026-07-28", error["data"]!["supported"]!.AsArray().Select(v => (string?)v));
        var bare = await mcp.Answer("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28"}}}""");
        Assert.Equal((Reply.Refused, Mcp.InvalidParams), (bare.Status, (int)Parse(bare.Json)["error"]!["code"]!));
        Assert.Equal(Reply.Ok, (await mcp.Answer(Stateless("tools/list"))).Status);
    }

    [Fact]
    public void The_headers_of_a_stateless_request_must_say_what_its_body_says()
    {
        var call = Stateless("tools/call", ""","name":"écho" """);
        var sent = Mcp.HeadersFor(call).ToDictionary(h => h.Name, h => h.Value, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(("2026-07-28", "tools/call"), (sent[Mcp.VersionHeader], sent[Mcp.MethodHeader]));
        Assert.StartsWith("=?base64?", sent[Mcp.NameHeader]);
        Assert.Null(Mcp.HeaderFault(call, sent.GetValueOrDefault));
        Assert.Equal(Mcp.HeaderMismatch, (int)Parse(Mcp.HeaderFault(call, _ => null))["error"]!["code"]!);
        sent[Mcp.NameHeader] = "echo";
        Assert.Contains("does not match", (string?)Parse(Mcp.HeaderFault(call, sent.GetValueOrDefault))["error"]!["message"]);
        Assert.Equal(new[] { Mcp.VersionHeader, Mcp.MethodHeader }, Mcp.HeadersFor(Stateless("tools/list")).Select(h => h.Name));
        Assert.Null(Mcp.HeaderFault("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", _ => null));
        Assert.Empty(Mcp.HeadersFor("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}"""));
    }

    [Fact]
    public async Task Every_tool_says_whether_it_only_reads_and_every_list_argument_what_it_holds()
    {
        var tools = Parse(await new Mcp(new[]
        {
            new AgentTool("list_pieces", "reads", Args.Schema(new Arg("ids", Args.Names, "ids"), new Arg("at", Args.Numbers, "a point"), new Arg("points", Args.Points, "points"),
                new Arg("rows", Args.Objects, "rows"), new Arg("stops", Args.Mixed, "either")), _ => Task.FromResult(new ToolResult(""))),
            new AgentTool("delete_piece", "removes", Args.Schema(), _ => Task.FromResult(new ToolResult(""))),
            new AgentTool("place_piece", "adds", Args.Schema(), _ => Task.FromResult(new ToolResult(""))),
        }, "1.0", "").Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}"""))["result"]!["tools"]!.AsArray();
        (bool, bool) Marks(int i) => ((bool?)tools[i]!["annotations"]!["readOnlyHint"] ?? false, (bool?)tools[i]!["annotations"]!["destructiveHint"] ?? false);
        Assert.Equal(((true, false), (false, true), (false, false)), (Marks(0), Marks(1), Marks(2)));
        var props = tools[0]!["inputSchema"]!["properties"]!;
        Assert.All(props.AsObject(), p => Assert.Equal("array", (string?)p.Value!["type"]));
        Assert.Equal(("string", "number", "number", "object"),
            ((string?)props["ids"]!["items"]!["type"], (string?)props["at"]!["items"]!["type"], (string?)props["points"]!["items"]!["items"]!["type"], (string?)props["rows"]!["items"]!["type"]));
        Assert.Empty(props["stops"]!["items"]!.AsObject());
        Assert.Empty(ToolEffects.Reads.Intersect(ToolEffects.Destroys));
    }

    static string CallOf(string tool, string args = "{}") => "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + args + "}}";

    [Fact]
    public async Task A_call_that_runs_long_answers_that_it_runs_on_and_await_result_gives_its_answer_later()
    {
        var slow = new TaskCompletionSource<ToolResult>();
        int settled = 0;
        var mcp = new Mcp(new[]
        {
            new AgentTool("import_module", "slow", Args.Schema(), _ => slow.Task),
            new AgentTool("list_pieces", "reads", Args.Schema(), _ => Task.FromResult(new ToolResult("two pieces"))),
            new AgentTool("place_piece", "changes", Args.Schema(), _ => Task.FromResult(new ToolResult("placed"))),
        }, "1.0", "", patience: TimeSpan.FromMilliseconds(40));
        mcp.Settled += () => settled++;
        async Task<(bool Error, string Text, int Pictures)> Ask(string tool, string args = "{}")
        {
            var result = Parse(await mcp.Handle(CallOf(tool, args)))["result"]!;
            return ((bool)result["isError"]!, (string?)result["content"]![0]!["text"] ?? "", result["content"]!.AsArray().Count - 1);
        }

        Assert.Equal((false, "Nothing is running or waiting to be read.", 0), await Ask(Mcp.AwaitName));
        var late = await Ask("import_module", """{"look":true}""");
        Assert.False(late.Error);
        Assert.Contains("still running", late.Text);
        Assert.Contains(Mcp.AwaitName, late.Text);
        Assert.Equal("import_module", mcp.Running);
        var refused = await Ask("place_piece");
        Assert.True(refused.Error);
        Assert.Contains("import_module is still running", refused.Text);
        Assert.Equal((false, "two pieces", 0), await Ask("list_pieces"));
        Assert.True((await Ask(Mcp.BatchName, """{"calls":[{"tool":"place_piece"}]}""")).Error);
        Assert.Contains("still running", (await Ask(Mcp.AwaitName)).Text);

        slow.SetResult(new ToolResult("made a pack", false, new[] { new byte[] { 137, 80, 78, 71 } }));
        for (int i = 0; i < 100 && settled == 0; i++) await Task.Delay(10);
        Assert.Equal((1, (string?)null), (settled, mcp.Running));
        Assert.Equal((false, "import_module: made a pack", 1), await Ask(Mcp.AwaitName));
        Assert.Equal((false, "Nothing is running or waiting to be read.", 0), await Ask(Mcp.AwaitName));
        Assert.Equal((false, "placed", 0), await Ask("place_piece"));
        var inBatch = await Ask(Mcp.BatchName, """{"calls":[{"tool":"await_result"}]}""");
        Assert.True(inBatch.Error);
    }

    [Fact]
    public async Task Listening_for_changes_is_acknowledged_with_none_agreed_and_ended_cleanly()
    {
        var mcp = Echo();
        var reply = await mcp.Answer(Stateless(Mcp.Listen, ""","notifications":{"toolsListChanged":true}"""));
        var acknowledged = Parse(Assert.Single(reply.First!));
        Assert.Equal((Mcp.Acknowledged, 9), ((string?)acknowledged["method"], (int)acknowledged["params"]!["_meta"]![Mcp.SubscriptionKey]!));
        Assert.Empty(acknowledged["params"]!["notifications"]!.AsObject());
        var ended = Parse(reply.Json)["result"]!;
        Assert.Equal(("complete", 9), ((string?)ended["resultType"], (int)ended["_meta"]![Mcp.SubscriptionKey]!));
        Assert.Equal(2, reply.Messages.Count());
        Assert.Equal(Mcp.NoSuchMethod, (int)Parse(await mcp.Handle("""{"jsonrpc":"2.0","id":1,"method":"subscriptions/listen"}"""))["error"]!["code"]!);
    }
}

public sealed class McpServerTests : IDisposable
{
    const string Token = "secret-token";
    readonly McpServer _server;
    readonly List<string> _bodies = new();

    public McpServerTests()
    {
        _server = new McpServer(0, Token, body =>
        {
            lock (_bodies) _bodies.Add(body);
            return Task.FromResult(new Reply(body.Contains("\"id\"") ? """{"ok":true}""" : null, body.Contains("refuse me") ? Reply.Refused : Reply.Ok, body.Contains("stream me") ? ["""{"first":true}"""] : null));
        });
        _server.Start();
    }

    public void Dispose() => _server.Dispose();

    [Fact]
    public async Task A_stateless_request_needs_its_headers_and_a_refusal_keeps_its_status()
    {
        var list = McpTests.Stateless("tools/list");
        var (bare, fault) = await Send("POST", "/mcp", list);
        Assert.Equal((400, Mcp.HeaderMismatch), (bare, (int)JsonNode.Parse(fault)!["error"]!["code"]!));
        Assert.Empty(_bodies);
        var headers = string.Concat(Mcp.HeadersFor(list).Select(h => $"{h.Name}: {h.Value}\r\n"));
        Assert.Equal((200, """{"ok":true}"""), await Send("POST", "/mcp", list, headers: headers));
        Assert.Equal(400, (await Send("POST", "/mcp", """{"jsonrpc":"2.0","id":1,"method":"refuse me"}""")).code);
    }

    [Fact]
    public async Task An_answer_of_several_messages_goes_out_as_an_event_stream_in_their_order()
    {
        var (code, body) = await Send("POST", "/mcp", """{"jsonrpc":"2.0","id":1,"method":"stream me"}""");
        Assert.Equal(200, code);
        Assert.Equal("event: message\ndata: {\"first\":true}\n\nevent: message\ndata: {\"ok\":true}\n\n", body);
    }

    async Task<(int code, string body)> Send(string method, string path, string? body, string? token = Token, string? host = null, string? origin = null, int? length = null, string headers = "")
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync("127.0.0.1", _server.Port);
        var stream = tcp.GetStream();
        var bytes = Encoding.UTF8.GetBytes(body ?? "");
        var head = new StringBuilder($"{method} {path} HTTP/1.1\r\nHost: {host ?? $"127.0.0.1:{_server.Port}"}\r\n");
        if (token != null) head.Append($"Authorization: Bearer {token}\r\n");
        if (origin != null) head.Append($"Origin: {origin}\r\n");
        head.Append(headers);
        if (body != null || length != null) head.Append($"Content-Type: application/json\r\nContent-Length: {length ?? bytes.Length}\r\n");
        head.Append("\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()));
        if (length == null) await stream.WriteAsync(bytes);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var all = await reader.ReadToEndAsync();
        var code = int.Parse(all.Split(' ')[1]);
        var split = all.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        return (code, split < 0 ? "" : all[(split + 4)..]);
    }

    [Fact]
    public async Task A_request_with_the_token_is_answered()
    {
        var (code, body) = await Send("POST", "/mcp", """{"jsonrpc":"2.0","id":1,"method":"ping"}""");
        Assert.Equal(200, code);
        Assert.Equal("""{"ok":true}""", body);
        Assert.Equal(1, _server.Calls);
    }

    [Fact]
    public async Task A_notification_is_accepted_with_no_body()
    {
        var (code, body) = await Send("POST", "/mcp", """{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        Assert.Equal(202, code);
        Assert.Equal("", body);
    }

    [Fact]
    public async Task No_token_or_a_wrong_one_is_refused_before_the_app_sees_it()
    {
        Assert.Equal(401, (await Send("POST", "/mcp", "{}", token: null)).code);
        Assert.Equal(401, (await Send("POST", "/mcp", "{}", token: "secret-tokem")).code);
        Assert.Empty(_bodies);
    }

    [Fact]
    public async Task Another_host_name_or_a_web_page_origin_is_refused()
    {
        Assert.Equal(403, (await Send("POST", "/mcp", "{}", host: $"evil.example:{_server.Port}")).code);
        Assert.Equal(403, (await Send("POST", "/mcp", "{}", origin: "https://evil.example")).code);
        Assert.Equal(200, (await Send("POST", "/mcp", """{"id":1}""", host: $"localhost:{_server.Port}", origin: $"http://localhost:{_server.Port}")).code);
        Assert.Single(_bodies);
    }

    [Fact]
    public async Task Only_post_to_the_endpoint_is_served()
    {
        Assert.Equal(405, (await Send("GET", "/mcp", null)).code);
        Assert.Equal(404, (await Send("POST", "/other", "{}")).code);
        Assert.Empty(_bodies);
    }

    [Fact]
    public async Task A_body_over_the_limit_is_refused_unread()
    {
        Assert.Equal(400, (await Send("POST", "/mcp", null, length: McpServer.BodyLimit + 1)).code);
        Assert.Empty(_bodies);
    }

    [Fact]
    public void A_second_server_on_a_port_in_use_fails_to_start()
    {
        using var other = new McpServer(_server.Port, Token, _ => Task.FromResult(new Reply(null)));
        Assert.ThrowsAny<SocketException>(other.Start);
    }
}

public partial class TableToolsTests
{
    readonly ClientSession _s;
    readonly GameServer _server;
    readonly List<string> _log = new();
    readonly Dictionary<string, AgentTool> _tools;
    bool _studio;

    public TableToolsTests()
    {
        var root = TestFolders.New();
        Directory.CreateDirectory(Path.Combine(root, "user.t"));
        File.WriteAllText(Path.Combine(root, "user.t", "pack.json"), Json.Serialize(new PackManifest
        {
            Id = "user.t", Name = "T",
            Pieces =
                { new PieceDef { Id = "user.t.bn", Name = "Battalion", Size = new Size2(2, 1), Counters = { new CounterDef { Name = "Strength", Max = 12, Default = 10 } }, TextLines = { new TextLineDef { Name = "Commander" } },
                    States = { new PieceStateDef { Name = "Formed" }, new PieceStateDef { Name = "Disordered" } } },
                  new PieceDef { Id = "user.t.gun", Name = "Battery", Size = new Size2(1, 1), Attachments = { new AttachmentDef { Piece = "user.t.limber", Offset = new Vec2(0, 2) } } },
                  new PieceDef { Id = "user.t.limber", Name = "Limber", Size = new Size2(1, 1) },
                  new PieceDef { Id = "user.t.smoke", Name = "Smoke", Tags = { "effect" } },
                  new PieceDef { Id = "user.t.note", Name = "Note", Tags = { NoteCard.Tag } },
                  new PieceDef { Id = "user.t.orders", Name = "Orders", Tags = { "book" }, States = { new PieceStateDef { Name = "1" }, new PieceStateDef { Name = "2" } } },
                  new PieceDef { Id = "user.t.front", Name = "Front door", Tags = { Doors.Tag } },
                  new PieceDef { Id = "user.t.back", Name = "Back door", Tags = { Doors.Tag } },
                  new PieceDef { Id = "user.t.house", Name = "House", Tags = { Doors.BuildingTag }, States = { House(false, false), House(true, false), House(false, true), House(true, true) } } },
        }));
        var store = new PackageStore(root);
        var g = new GameState { Name = "Test", Packs = { "user.t" } };
        g.Layers[Layers.Umpire] = new List<PieceInstance>
        {
            new() { Id = "p-1", Def = "pack.gun", Label = "Gun A", Pos = new Vec2(1, 2) },
            new() { Id = "p-2", Def = "pack.horse", Label = "Hussars" },
        };
        _server = new GameServer(g, store);
        _s = new ClientSession(store);
        _s.Send = c => Deliver(_server.Handle(1, c));
        _s.Request = m => Deliver(_server.Request(1, m));
        Deliver(_server.Join(1, new JoinRequest { Name = "Host" }));
        _tools = new TableTools(() => _s, () => _studio, _ => Task.CompletedTask, _log.Add).Tools().ToDictionary(t => t.Name);
    }

    void Deliver(List<Outgoing> outs)
    {
        foreach (var o in outs)
            switch (o.Message)
            {
                case CommandMessage cm:
                    _s.OnCommand(cm.Command);
                    break;
                case JoinResult jr:
                    _s.OnJoined(jr);
                    break;
                case ScriptConsole or ScriptList:
                    _s.OnScriptMessage(o.Message);
                    break;
                case ErrorMessage em:
                    _s.OnError(em.Text);
                    break;
            }
        if (_server.ConsoleOut() is { Count: > 0 } said) Deliver(said);
    }

    async Task<ToolResult> Call(string tool, object args) => await _tools[tool].Run(JsonSerializer.SerializeToElement(args));

    double _now;

    void Frame() => Deliver(_server.Scripts.Tick(_now += 0.02));

    [Fact]
    public async Task Pieces_are_listed_and_filtered()
    {
        var all = await Call("list_pieces", new { });
        Assert.StartsWith("2 pieces", all.Text);
        var one = await Call("list_pieces", new { filter = "huss" });
        Assert.StartsWith("1 pieces", one.Text);
        Assert.Contains("\"p-2\"", one.Text);
    }

    [Fact]
    public async Task A_held_piece_marked_ready_is_released_and_recalled()
    {
        Assert.False((await Call("stow_pieces", new { holder = "p-1", ids = new[] { "p-2" } })).IsError);
        Assert.Equal("p-2", _s.View.Find(Layers.Umpire, "p-1")!.Ready?.Id);
        Assert.Contains("no ready piece", (await Call("ready_piece", new { holder = "p-1", action = "clear" })).Text);
        Assert.True((await Call("ready_piece", new { holder = "p-1", action = "release" })).IsError);
        var mark = await Call("ready_piece", new { holder = "p-1", action = "mark", id = "p-2" });
        Assert.False(mark.IsError, mark.Text);
        Assert.Contains("holds its ready piece p-2", mark.Text);
        var release = await Call("ready_piece", new { holder = "p-1", action = "release" });
        Assert.Contains("is on the table", release.Text);
        Assert.NotNull(_s.View.Find(Layers.Umpire, "p-2"));
        Assert.True((await Call("ready_piece", new { holder = "p-1", action = "release" })).IsError);
        Assert.Contains("holds its ready piece", (await Call("ready_piece", new { holder = "p-1", action = "recall" })).Text);
        Assert.Null(_s.View.Find(Layers.Umpire, "p-2"));
        Assert.Contains("no ready piece", (await Call("ready_piece", new { holder = "p-1", action = "clear" })).Text);
        Assert.True((await Call("ready_piece", new { holder = "p-1", action = "shout" })).IsError);
    }

    [Fact]
    public async Task Pieces_are_put_into_another_and_taken_out_again()
    {
        var put = await Call("stow_pieces", new { holder = "p-1", ids = new[] { "p-2", "p-9" } });
        Assert.False(put.IsError, put.Text);
        Assert.Contains("holds 1 now", put.Text);
        Assert.Contains("No such piece: p-9", put.Text);
        Assert.Null(_s.View.Find(Layers.Umpire, "p-2"));
        Assert.Contains("\"holds\":1", (await Call("list_pieces", new { })).Text);
        var none = await Call("unstow_piece", new { holder = "p-1", id = "nobody" });
        Assert.True(none.IsError);
        var back = await Call("unstow_piece", new { holder = "p-1", x = 4, z = 5, turn = 90 });
        Assert.False(back.IsError, back.Text);
        var p = _s.View.Find(Layers.Umpire, "p-2")!;
        Assert.Equal((new Vec2(4, 5), 90.0), (p.Pos, p.RotDeg));
        Assert.Null(_s.View.Find(Layers.Umpire, "p-1")!.Stowed);
    }

    [Fact]
    public async Task A_change_undone_is_redone_and_options_tags_and_description_are_set()
    {
        var set = await Call("set_piece_options", new { id = "p-1", collides = false, thrown_for_real = true });
        Assert.False(set.IsError, set.Text);
        var p = _s.View.Find(Layers.Umpire, "p-1")!;
        Assert.Equal((true, true), (p.NoCollision, p.PhysicalRoll));
        var values = await Call("set_piece_values", new { id = "p-1", note = "Holds the bridge", tags = new[] { "guard", " guard", "reserve" } });
        Assert.False(values.IsError, values.Text);
        p = _s.View.Find(Layers.Umpire, "p-1")!;
        Assert.Equal(("Holds the bridge", "guard,reserve"), (p.Note, string.Join(",", p.Tags!)));
        Assert.False((await Call("undo", new { })).IsError);
        Assert.False((await Call("redo", new { })).IsError);
        Assert.Equal("guard,reserve", string.Join(",", _s.View.Find(Layers.Umpire, "p-1")!.Tags!));
        Assert.True((await Call("redo", new { })).IsError);
    }

    [Fact]
    public async Task A_script_written_runs_and_its_prints_come_back()
    {
        var r = await Call("write_script", new { id = "p-1", text = "function on_load() print('ready ' .. self.name) end\n" });
        Assert.False(r.IsError, r.Text);
        Assert.Contains("ready", r.Text);
        Assert.Equal("function on_load() print('ready ' .. self.name) end\n", _s.View.Find(Layers.Umpire, "p-1")!.Script);
        Assert.Contains(_log, l => l.Contains("Gun A"));
        Assert.Contains(_s.MyUndoable, _ => true);
        var read = await Call("read_script", new { id = "p-1" });
        Assert.Contains("own script", read.Text);
        Assert.Contains("print('ready '", read.Text);
    }

    [Fact]
    public async Task A_hostile_script_is_refused_and_not_sent()
    {
        var r = await Call("write_script", new { id = "p-1", text = "WebRequest.get('http://x', function() end)" });
        Assert.True(r.IsError);
        Assert.Contains("calls the web", r.Text);
        Assert.Null(_s.View.Find(Layers.Umpire, "p-1")!.Script);
    }

    [Fact]
    public async Task A_script_error_is_reported_with_its_line()
    {
        var r = await Call("write_script", new { id = "p-2", text = "function on_load()\n  local x = nil\n  x.y = 1\nend\n" });
        Assert.Contains("error", r.Text);
        Assert.Contains("line 3", r.Text);
        var console = await Call("read_console", new { errors_only = true });
        Assert.Contains("Hussars", console.Text);
    }

    [Fact]
    public async Task Lua_runs_in_the_global_script_and_returns_its_value()
    {
        var r = await Call("run_lua", new { code = "return 6 * 7" });
        Assert.False(r.IsError, r.Text);
        Assert.Contains("= 42", r.Text);
    }

    [Fact]
    public async Task The_console_reads_from_a_seq_on()
    {
        await Call("run_lua", new { code = "print('one')" });
        var first = await Call("read_console", new { });
        var last = long.Parse(first.Text.Split(' ')[2].TrimEnd(';'));
        await Call("run_lua", new { code = "print('two')" });
        var fresh = await Call("read_console", new { since = last });
        Assert.Contains("two", fresh.Text);
        Assert.DoesNotContain("one", fresh.Text);
    }

    [Fact]
    public async Task In_the_piece_studio_writing_a_piece_s_script_points_at_the_studio_tool()
    {
        _studio = true;
        var r = await Call("write_script", new { id = "p-1", text = "x = 1" });
        Assert.True(r.IsError);
        Assert.Contains("studio_write_script", r.Text);
    }

    [Fact]
    public async Task A_kind_from_the_game_s_packs_is_placed_set_moved_taken_off_and_put_back_by_undo()
    {
        Assert.Contains("Battalion", (await Call("list_kinds", new { })).Text);
        var placed = await Call("place_piece", new { kind = "user.t.bn", x = 2.5, z = 3, turn = 0, label = "I/IR 14" });
        Assert.False(placed.IsError, placed.Text);
        Assert.Contains("at 2.5, 3", placed.Text);
        var id = _s.View.Layer(Layers.Umpire).Single(p => p.Def == "user.t.bn").Id;
        var set = await Call("set_piece_values", new { id, state = 2, counters = new Dictionary<string, int> { ["strength"] = 40 }, text = new Dictionary<string, string> { ["Commander"] = "Maj. Krafft" } });
        Assert.False(set.IsError, set.Text);
        var p = _s.View.Find(Layers.Umpire, id)!;
        Assert.Equal((1, 12, "Maj. Krafft"), (p.State, p.Counters["Strength"], p.Text["Commander"]));
        Assert.True((await Call("set_piece_values", new { id, state = 3 })).IsError);
        await Call("move_piece", new { id, x = 4.0, turn = 30.0 });
        Assert.Equal((4.0, 3.0, 30.0), (_s.View.Find(Layers.Umpire, id)!.Pos.X, _s.View.Find(Layers.Umpire, id)!.Pos.Z, _s.View.Find(Layers.Umpire, id)!.RotDeg));
        await Call("delete_piece", new { id });
        Assert.Null(_s.View.Find(Layers.Umpire, id));
        await Call("undo", new { });
        Assert.NotNull(_s.View.Find(Layers.Umpire, id));
        Assert.Contains(_log, l => l.StartsWith("placed Battalion"));
    }

    [Fact]
    public async Task Many_pieces_go_down_in_a_formation_facing_the_way_asked()
    {
        var r = await Call("place_pieces", new { kind = "user.t.bn", count = 4, x = 10.0, z = 5.0, formation = "line", facing = 90.0, labels = new[] { "A", "B", "C", "D" } });
        Assert.False(r.IsError, r.Text);
        var placed = _s.View.Layer(Layers.Umpire).Where(p => p.Def == "user.t.bn").ToList();
        Assert.Equal(4, placed.Count);
        Assert.All(placed, p => Assert.Equal(10.0, p.Pos.X, 3));
        Assert.Equal(new[] { "A", "B", "C", "D" }, placed.OrderBy(p => p.Pos.Z).Select(p => p.Label));
        Assert.All(placed, p => Assert.Equal(90.0, p.RotDeg));
    }

    [Fact]
    public async Task The_new_columns_and_the_old_names_form_up_and_the_tool_lists_them_by_group()
    {
        Assert.Contains("columns, facing their way of march: column, staggered-column, herringbone", _tools["form_up"].Description);
        var r = await Call("place_pieces", new { kind = "user.t.bn", count = 4, x = 0.0, z = 0.0, formation = "herringbone", facing = 180.0 });
        Assert.False(r.IsError, r.Text);
        var placed = _s.View.Layer(Layers.Umpire).Where(p => p.Def == "user.t.bn").ToList();
        Assert.Equal(new[] { 135.0, 225.0 }, placed.Select(p => Math.Round(p.RotDeg, 3)).Distinct().OrderBy(x => x));
        var ids = placed.Select(p => p.Id).ToArray();
        Assert.False((await Call("form_up", new { ids, formation = "block" })).IsError);
        var block = ids.Select(id => _s.View.Find(Layers.Umpire, id)!).ToList();
        Assert.Equal(4, block.Select(p => (Math.Round(p.Pos.X, 4), Math.Round(p.Pos.Z, 4))).Distinct().Count());
        Assert.All(block, p => Assert.Equal(180, p.RotDeg, 3));
        Assert.False((await Call("form_up", new { ids, formation = "arrowhead" })).IsError);
        Assert.True((await Call("form_up", new { ids, formation = "phalanx-of-doom" })).IsError);
    }

    [Fact]
    public async Task Pieces_are_strung_along_a_drawn_path_and_formed_up_along_another()
    {
        var r = await Call("place_pieces", new { kind = "user.t.bn", count = 3, path = new[] { new[] { 0.0, 0.0 }, new[] { 4.0, 4.0 }, new[] { 8.0, 0.0 } } });
        Assert.False(r.IsError, r.Text);
        var placed = _s.View.Layer(Layers.Umpire).Where(p => p.Def == "user.t.bn").OrderBy(p => p.Pos.X).ToList();
        Assert.Equal(new[] { (0.0, 0.0), (4.0, 4.0), (8.0, 0.0) }, placed.Select(p => (Math.Round(p.Pos.X, 6), Math.Round(p.Pos.Z, 6))));
        Assert.Equal(180, placed[1].RotDeg, 3);
        var ids = placed.Select(p => p.Id).ToArray();
        var formed = await Call("form_up", new { ids, formation = "stretch", path = new[] { new[] { 0.0, 10.0 }, new[] { 0.0, 20.0 } } });
        Assert.False(formed.IsError, formed.Text);
        var now = ids.Select(id => _s.View.Find(Layers.Umpire, id)!).OrderBy(p => p.Pos.Z).ToList();
        Assert.Equal(new[] { 10.0, 15.0, 20.0 }, now.Select(p => Math.Round(p.Pos.Z, 6)));
        Assert.All(now, p => Assert.Equal(90, p.RotDeg, 3));
        Assert.True((await Call("form_up", new { ids, formation = "line", path = new[] { new[] { 0.0, 0.0 }, new[] { 5.0, 0.0 } } })).IsError);
        Assert.True((await Call("place_pieces", new { kind = "user.t.bn", count = 2, path = new[] { new[] { 1.0, 1.0 }, new[] { 1.0, 1.0 } } })).IsError);
        Assert.True((await Call("place_pieces", new { kind = "user.t.bn", count = 2 })).IsError);
    }

    [Fact]
    public async Task A_button_and_a_menu_row_a_script_made_are_pressed_as_a_player_does()
    {
        await Call("write_script", new { id = "p-1", text = "function on_load()\n  self.button{ face = 'front', x = 0, z = 0, w = 0.4, h = 0.2, label = 'Fire', on_click = 'fire' }\n  self.menu_add('Rally', 'rally')\nend\nfunction fire(who) print('bang') end\nfunction rally(who) print('rallied') end\n" });
        var list = await Call("list_buttons", new { id = "p-1" });
        Assert.Contains("Fire", list.Text);
        Assert.Contains("Rally", list.Text);
        var fired = await Call("press_button", new { id = "p-1", label = "fire" });
        Assert.False(fired.IsError, fired.Text);
        Assert.Contains("bang", fired.Text);
        var rallied = await Call("pick_menu_row", new { id = "p-1", label = "Rally" });
        Assert.Contains("rallied", rallied.Text);
        Assert.True((await Call("press_button", new { id = "p-1", label = "nope" })).IsError);
    }

    [Fact]
    public async Task A_piece_is_locked_tinted_sized_and_turned_over()
    {
        var r = await Call("set_piece_options", new { id = "p-1", locked = true, tint = "#336699", scale = 1.5, face_down = true });
        Assert.False(r.IsError, r.Text);
        var p = _s.View.Find(Layers.Umpire, "p-1")!;
        Assert.Equal((true, "#336699", 1.5, true), (p.Locked, p.TintOverride, p.Scale, p.FaceDown));
    }

    [Fact]
    public async Task The_turn_ends_and_the_clock_is_set()
    {
        var set = await Call("set_clock", new { turn = 3, time = "1813-10-16T08:00", minutes_per_turn = 30 });
        Assert.False(set.IsError, set.Text);
        Assert.Equal(("1813-10-16T08:00", 1800), (_s.View.Clock.GameTime, _s.View.Clock.TurnSeconds));
        var ended = await Call("end_turn", new { });
        Assert.False(ended.IsError, ended.Text);
        Assert.Equal(4, _s.View.Clock.Turn);
        Assert.True((await Call("set_clock", new { time = "tomorrow" })).IsError);
    }

    [Fact]
    public async Task The_clock_s_answers_say_the_moon_s_phase()
    {
        var set = await Call("set_clock", new { time = "2024-01-25T18:00" });
        Assert.False(set.IsError, set.Text);
        Assert.Contains("· Moon full, 100% lit.", set.Text);
        Assert.Contains("\"moon\":\"Moon full, 100% lit\"", (await Call("read_scenario", new { })).Text);
    }

    [Fact]
    public async Task Dice_come_back_with_their_results_and_the_log_gets_a_line()
    {
        var r = await Call("roll_dice", new { count = 3, sides = 6, label = "volley" });
        Assert.False(r.IsError, r.Text);
        Assert.StartsWith("3d6:", r.Text);
        Assert.False((await Call("say", new { text = "The guns open fire." })).IsError);
    }

    [Fact]
    public async Task A_line_goes_to_everyone_to_the_umpires_alone_or_out_of_a_piece_s_mouth()
    {
        var said = new List<Command>();
        _s.Applied += said.Add;
        Assert.False((await Call("say", new { text = "He lies about the ford", to = "umpires" })).IsError);
        Assert.True(said[^1] is Say { To: Say.ToUmpires, Text: "He lies about the ford" });
        Assert.True((await Call("say", new { text = "Psst", to = "Nobody Here" })).IsError);
        var placed = await Call("place_piece", new { kind = "user.t.bn", x = 1, z = 1 });
        Assert.False(placed.IsError, placed.Text);
        var piece = _s.View.Layer(Layers.Umpire)[^1].Id;
        var spoken = await Call("say", new { text = "Who goes there?", @as = piece, loudness = "shout" });
        Assert.Equal("Spoken.", spoken.Text);
        Assert.True(said[^1] is Speak { Loud: Earshot.Shout, Text: "Who goes there?" } line && line.Id == piece);
        Assert.True((await Call("say", new { text = "x", @as = piece, loudness = "bellow" })).IsError);
        Assert.True((await Call("say", new { text = "x", @as = "p-404" })).IsError);
        Assert.False((await Call("place_piece", new { kind = "user.t.bn", x = 2, z = 1 })).IsError);
        var other = _s.View.Layer(Layers.Umpire)[^1].Id;
        Assert.Equal("Spoken.", (await Call("say", new { text = "The ford is mined", @as = piece, loudness = "whisper", to_piece = other })).Text);
        Assert.True(said[^1] is Speak { Loud: Earshot.Whisper, Text: "The ford is mined" } whisper && whisper.To == other && whisper.ToName != null);
        Assert.True((await Call("say", new { text = "x", @as = piece, loudness = "say", to_piece = other })).IsError);
        Assert.True((await Call("say", new { text = "x", @as = piece, loudness = "whisper", to_piece = "p-404" })).IsError);
    }

    [Fact]
    public async Task Lines_zones_light_wind_and_the_map_scale_are_set()
    {
        Assert.False((await Call("draw", new { points = new[] { new[] { 0.0, 0.0 }, new[] { 5.0, 5.0 } }, arrow = true })).IsError);
        var drawn = _s.View.DrawLayer(Layers.Umpire);
        Assert.Equal(2, drawn.Count);
        var barbs = drawn[1].Points;
        var between = new Vec2((barbs[0].X + barbs[2].X) / 2, (barbs[0].Z + barbs[2].Z) / 2);
        Assert.Equal(Polyline.HeadLength(Math.Sqrt(50), drawn[0].Width), (barbs[1] - between).Length, 6);
        Assert.False((await Call("set_zone", new { name = "North", owner = "Ann", polygon = new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 0.0 }, new[] { 10.0, 10.0 } } })).IsError);
        Assert.Equal("North", Assert.Single(_s.View.Zones).Name);
        Assert.False((await Call("set_light", new { sun = 0.2, wind_from = 90.0, wind_strength = 3.0 })).IsError);
        Assert.Equal((0.2, 90.0, 3.0), (_s.View.Lighting.SunEnergy, _s.View.Wind.From, _s.View.Wind.Strength));
        Assert.False((await Call("set_map_scale", new { metres_per_unit = 50.0, units = "pace" })).IsError);
        Assert.Equal((1 / 50.0, "pace"), (_s.View.Calibration.UnitsPerMeter!.Value, _s.View.Calibration.Units));
    }

    [Fact]
    public async Task A_grid_is_laid_a_zone_removed_and_a_piece_noted_and_turned_into_another_kind()
    {
        Assert.False((await Call("set_grid", new { kind = "square", cell = 25.0, divisions = 5 })).IsError);
        Assert.Equal(("square", 25.0, 5), (_s.View.Grid!.Kind, _s.View.Grid.Pitch, _s.View.Grid.Subdivisions));
        Assert.True((await Call("set_grid", new { kind = "octagon" })).IsError);
        Assert.True((await Call("set_grid", new { kind = "hex", cell = 0.0 })).IsError);
        Assert.Equal("square", _s.View.Grid!.Kind);
        Assert.False((await Call("set_grid", new { kind = "hex", snap = true })).IsError);
        Assert.False((await Call("set_grid", new { kind = "square" })).IsError);
        Assert.True(_s.View.Grid!.Snap);
        await Call("set_zone", new { name = "North", owner = "Ann", polygon = new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 0.0 }, new[] { 10.0, 10.0 } } });
        Assert.False((await Call("set_zone", new { name = "north", remove = true })).IsError);
        Assert.Empty(_s.View.Zones);
        Assert.True((await Call("set_zone", new { name = "North", remove = true })).IsError);
        var set = await Call("set_piece_values", new { id = "p-1", note = "Two guns short", kind = "user.t.bn" });
        Assert.False(set.IsError, set.Text);
        var p = _s.View.Find(Layers.Umpire, "p-1")!;
        Assert.Equal(("Two guns short", "user.t.bn", 1.0, 2.0), (p.Note, p.Def, p.Pos.X, p.Pos.Z));
        Assert.True((await Call("set_piece_values", new { id = "p-1", kind = "user.t.nothing" })).IsError);
    }

    [Fact]
    public async Task The_table_under_the_map_is_set_with_the_light_and_leaves_the_light_as_it_was()
    {
        await Call("set_light", new { sun = 0.3, warmth = 0.4 });
        Assert.False((await Call("set_light", new { table_shade = 0.5 })).IsError);
        Assert.Equal((0.5, 0.3, 0.4), (_s.View.Lighting.TableShade, _s.View.Lighting.SunEnergy, _s.View.Lighting.Warmth));
        await Call("set_light", new { ambient = 0.2 });
        Assert.Equal(0.5, _s.View.Lighting.TableShade);
        await Call("set_light", new { table_shade = 3.0 });
        Assert.Equal(KTable.Core.Model.Lighting.SeeThrough, _s.View.Lighting.TableShade);
        Assert.True(KTable.Core.Model.Lighting.IsSeeThrough(_s.View.Lighting.TableShade));
        Assert.False(KTable.Core.Model.Lighting.IsSeeThrough(KTable.Core.Model.Lighting.Black));
    }

    [Fact]
    public void Every_built_in_backdrop_ships_beside_the_app()
    {
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "KriegsspielTable.sln"))) repo = repo.Parent;
        Assert.NotNull(repo);
        var dir = Path.Combine(repo!.FullName, "src", "App", "backdrops");
        var shipped = Backdrops.All.Where(b => b.Painted == 0).Select(b => b.File).ToList();
        Assert.All(shipped, f => Assert.True(File.Exists(Path.Combine(dir, f)), f));
        Assert.DoesNotContain(Directory.GetFiles(dir).Select(Path.GetFileName), f => !f!.StartsWith('.') && !shipped.Contains(f));
    }

    [Fact]
    public async Task A_backdrop_is_set_with_the_light_by_name_and_an_unknown_one_changes_nothing()
    {
        Assert.False((await Call("set_light", new { backdrop = "island-beach" })).IsError);
        Assert.Equal("island-beach", _s.View.Lighting.Backdrop);
        var refused = await Call("set_light", new { backdrop = "the moon", sun = 0.1 });
        Assert.True(refused.IsError);
        Assert.Equal("island-beach", _s.View.Lighting.Backdrop);
        Assert.NotEqual(0.1, _s.View.Lighting.SunEnergy);
        await Call("set_light", new { backdrop = "none" });
        Assert.Equal(Backdrops.None, _s.View.Lighting.Backdrop);
    }

    [Fact]
    public async Task A_sky_backdrop_brings_its_light_unless_the_light_is_given_too()
    {
        Assert.False((await Call("set_light", new { backdrop = "open-sky-night" })).IsError);
        Assert.True(LightPresets.Same(LightPresets.Named(LightPresets.MoonlitNight)!, _s.View.Lighting));
        await Call("set_light", new { backdrop = "open-sky-day", sun = 0.9 });
        Assert.Equal(("open-sky-day", 0.9), (_s.View.Lighting.Backdrop, _s.View.Lighting.SunEnergy));
        await Call("set_light", new { backdrop = "island-beach" });
        Assert.Equal(0.9, _s.View.Lighting.SunEnergy);
    }

    [Fact]
    public async Task A_solid_colour_backdrop_is_taken_and_a_malformed_one_refused()
    {
        Assert.False((await Call("set_light", new { backdrop = "#2A3040" })).IsError);
        Assert.Equal("#2a3040", _s.View.Lighting.Backdrop);
        Assert.True((await Call("set_light", new { backdrop = "#2A30" })).IsError);
        Assert.True(Backdrops.IsKnown("#2a3040") && !Backdrops.IsKnown("#zzzzzz"));
    }

    [Fact]
    public async Task Drawn_lines_are_listed_near_a_point_and_erased_by_id_or_by_place()
    {
        var arrow = await Call("draw", new { points = new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 0.0 } }, arrow = true });
        Assert.False(arrow.IsError, arrow.Text);
        await Call("draw", new { points = new[] { new[] { 50.0, 50.0 }, new[] { 60.0, 50.0 } } });
        var ids = _s.View.DrawLayer(Layers.Umpire).Select(x => x.Id).ToList();
        Assert.Equal(3, ids.Count);
        Assert.Contains(ids[0], arrow.Text);
        var near = await Call("list_drawings", new { near = new[] { 55.0, 51.0 }, radius = 2.0 });
        Assert.Contains(ids[2], near.Text);
        Assert.DoesNotContain(ids[0], near.Text);
        Assert.Contains("No drawn line", (await Call("list_drawings", new { near = new[] { -40.0, -40.0 } })).Text);
        var byPlace = await Call("erase_drawings", new { near = new[] { 10.0, 0.0 }, radius = 0.5 });
        Assert.False(byPlace.IsError, byPlace.Text);
        Assert.Equal(new[] { ids[2] }, _s.View.DrawLayer(Layers.Umpire).Select(x => x.Id));
        var byId = await Call("erase_drawings", new { ids = new[] { ids[2], "d-nope" } });
        Assert.Contains("Not found: d-nope", byId.Text);
        Assert.Empty(_s.View.DrawLayer(Layers.Umpire));
        Assert.True((await Call("erase_drawings", new { })).IsError);
    }

    [Fact]
    public async Task The_briefing_is_written_read_back_and_cleared()
    {
        Assert.Contains("No briefing", (await Call("read_briefing", new { })).Text);
        var set = await Call("set_briefing", new { text = "# 18:00\r\nBülow holds Plancenoit." });
        Assert.False(set.IsError, set.Text);
        Assert.Equal("# 18:00\nBülow holds Plancenoit.", _s.View.Briefing);
        Assert.Contains("Plancenoit", (await Call("read_briefing", new { })).Text);
        await Call("set_briefing", new { text = "" });
        Assert.Null(_s.View.Briefing);
        _studio = true;
        Assert.True((await Call("set_briefing", new { text = "x" })).IsError);
    }

    [Fact]
    public async Task A_kind_from_a_pack_the_game_does_not_use_is_refused()
    {
        var r = await Call("place_piece", new { kind = "pack.nowhere", x = 0, z = 0 });
        Assert.True(r.IsError);
        Assert.Contains("list_kinds", r.Text);
    }

    [Fact]
    public async Task In_the_piece_studio_the_table_tools_do_not_change_the_table()
    {
        _studio = true;
        var r = await Call("place_piece", new { kind = "user.t.bn", x = 0, z = 0 });
        Assert.True(r.IsError);
        Assert.Contains("studio_", r.Text);
    }

    [Fact]
    public async Task With_nothing_open_every_tool_says_so()
    {
        var none = new TableTools(() => null, () => false, _ => Task.CompletedTask, _ => { }).Tools().First(t => t.Name == "list_pieces");
        var r = await none.Run(JsonSerializer.SerializeToElement(new { }));
        Assert.True(r.IsError);
        Assert.Contains("No game is open", r.Text);
    }
}
