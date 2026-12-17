using System.Text;
using System.Text.Json;

namespace LocalAIStarterPack.Services;

public static class PromptStream
{
    // Report counts only. A reasoning delta or partial interview JSON must
    // never be rendered as the final answer in Chat.
    public static async Task<string> ReadAsync(HttpContent content, Action<int> progress, CancellationToken token)
    {
        if (content.Headers.ContentType?.MediaType != "text/event-stream")
        {
            await content.LoadIntoBufferAsync(2_000_000,token);
            using var json=JsonDocument.Parse(await content.ReadAsStringAsync(token));
            return json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()??"";
        }
        using var reader=new StreamReader(await content.ReadAsStreamAsync(token));
        var answer=new StringBuilder();
        bool complete=false;
        long last=0;
        while(await reader.ReadLineAsync(token) is {} line)
        {
            if(!line.StartsWith("data:",StringComparison.Ordinal)) continue;
            var payload=line[5..].Trim();
            if(payload=="[DONE]"){complete=true;break;}
            if(payload.Length==0) continue;
            using var item=JsonDocument.Parse(payload);
            if(item.RootElement.TryGetProperty("error",out _)) throw new InvalidDataException("Strata stopped generating. Try again.");
            if(!item.RootElement.TryGetProperty("choices",out var choices) || choices.GetArrayLength()==0) continue;
            var first=choices[0];
            if (first.TryGetProperty("finish_reason",out var end) && end.ValueKind==JsonValueKind.String)
            {
                if (end.GetString()=="length") throw new InvalidDataException("The response exceeded the limit. Shorten the brief and try again.");
                complete=true;
            }
            if(!first.TryGetProperty("delta",out var delta) || !delta.TryGetProperty("content",out var text) ||
                text.ValueKind!=JsonValueKind.String) continue;
            answer.Append(text.GetString());
            if(answer.Length>500_000) throw new InvalidDataException("Response too large.");
            if(Environment.TickCount64-last>=250) {last=Environment.TickCount64;progress(answer.Length);}
        }
        if(!complete) throw new InvalidDataException("Strata disconnected before finishing. Try again.");
        progress(answer.Length);
        return answer.ToString();
    }
}
