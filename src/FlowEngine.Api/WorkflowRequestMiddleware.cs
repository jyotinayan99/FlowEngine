using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace FlowEngine.Api;

internal sealed partial class WorkflowRequestMiddleware(RequestDelegate next, IOptions<ApiLimits> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (!HttpMethods.IsPost(request.Method))
        {
            await next(context);
            return;
        }
        if (!request.HasJsonContentType())
        {
            await WorkflowProblems.Write(context, 415);
            return;
        }
        int maximum = options.Value.MaxRequestBodyBytes;
        if (request.ContentLength > maximum)
        {
            await WorkflowProblems.Write(context, 413);
            return;
        }

        using var body = new MemoryStream();
        var original = request.Body;
        var buffer = new byte[16384];
        int count;
        while ((count = await original.ReadAsync(buffer, context.RequestAborted)) > 0)
        {
            if (body.Length + count > maximum)
            {
                await WorkflowProblems.Write(context, 413);
                return;
            }
            await body.WriteAsync(buffer.AsMemory(0, count), context.RequestAborted);
        }
        body.Position = 0;
        if (HasUnsupportedJsonSyntax(body))
        {
            await WorkflowProblems.Write(context, 400);
            return;
        }
        body.Position = 0;
        request.Body = body;
        try
        {
            await next(context);
        }
        finally
        {
            request.Body = original;
        }
    }

    // Json.NET also accepts JavaScript syntax. Restrict unquoted tokens to JSON
    // before the MVC formatter checks document structure and duplicate keys.
    [GeneratedRegex(@"\A(?:true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)\z")]
    private static partial Regex ScalarToken();

    private static bool HasUnsupportedJsonSyntax(MemoryStream body)
    {
        string json;
        try
        {
            json = new UTF8Encoding(false, true).GetString(body.GetBuffer(), 0, (int)body.Length);
        }
        catch (DecoderFallbackException)
        {
            return true;
        }

        const string separators = " \t\r\n{}[]:,\"";
        char previous = '\0';
        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];
            if (c is ' ' or '\t' or '\r' or '\n') continue;
            if (c == '"')
            {
                while (++i < json.Length && json[i] != '"')
                {
                    if (json[i] < ' ') return true;
                    if (json[i] == '\\' && (++i >= json.Length || !"\"\\/bfnrtu".Contains(json[i])))
                        return true;
                }
                if (i == json.Length) return true;
            }
            else if (c == ',')
            {
                if (previous is ',' or '[' or ':') return true;
            }
            else if (c is '}' or ']')
            {
                if (previous == ',') return true;
            }
            else if (c == ':')
            {
                if (previous != '"') return true;
            }
            else if (c is not ('{' or '['))
            {
                int start = i;
                while (i + 1 < json.Length && !separators.Contains(json[i + 1])) i++;
                if (!ScalarToken().IsMatch(json.AsSpan(start, i - start + 1))) return true;
            }
            previous = c;
        }
        return false;
    }
}
