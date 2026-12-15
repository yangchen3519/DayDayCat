using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DayDayCat;

// Inspect outbound payloads without opening a network connection.
sealed class ApiChecks : HttpMessageHandler
{
    const string Industry = "建筑设计", Source = "https://example.org/news";
    object reply;
    string requestText;
    string chatUrl;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var json = LocalStore.Json();
        requestText = await request.Content.ReadAsStringAsync();
        var body = json.Deserialize<Dictionary<string, object>>(requestText);
        if (chatUrl != null)
        {
            if (request.RequestUri.AbsoluteUri != chatUrl || request.Headers.Authorization.Scheme != "Bearer" ||
                request.Headers.Authorization.Parameter != "not-an-openai-key" || body.ContainsKey("input") ||
                body.ContainsKey("tools") || !body.ContainsKey("messages") || requestText.Contains("私人备注") ||
                requestText.Contains("not-an-openai-key")) throw new Exception("Unexpected chat request");
            string content = "```json\n" + json.Serialize(reply) + "\n```";
            return new HttpResponseMessage { Content = new StringContent(json.Serialize(new {
                choices = new[] { new { message = new { content } } }
            })) };
        }
        string input = (string)body["input"];
        if ((string)json.Deserialize<Dictionary<string, object>>(input)["Industry"] != Industry ||
            requestText.Contains("GPU") || requestText.Contains("私人备注") || requestText.Contains("其他行业"))
            throw new Exception("Unexpected industry context or personal data in request");
        string text = json.Serialize(reply);
        var result = new { status = "completed", output = new object[] {
            new { type = "web_search_call", status = "completed", action = new { sources = new[] { new { url = Source } } } },
            new { type = "message", content = new[] { new { type = "output_text", text } } }
        } };
        return new HttpResponseMessage { Content = new StringContent(json.Serialize(result)) };
    }

    public static void Run()
    {
        var handler = new ApiChecks();
        using (var client = new HttpClient(handler))
        {
            var api = new ModelClient("fake", "fake", CancellationToken.None, client);
            var date = new DateTime(2028, 3, 1);
            var planner = new Planner { Industry = Industry };
            planner.Exercises["old"] = new Exercise { Topic = "其他行业" };
            planner.Exercises["recent"] = new Exercise { Topic = "空间布局", Industry = Industry };
            handler.reply = new { Stories = new[] { new Article { Date = Planner.Key(date), Url = Source,
                Title = "示例", Summary = "摘要", Detail = "详情", Impact = "影响" } } };
            if (api.Brief(date, Industry, new[] { "近期标题" }, "专注旧城改造").GetAwaiter().GetResult().Count != 1 ||
                !handler.requestText.Contains("近期标题") || !handler.requestText.Contains("专注旧城改造"))
                throw new Exception("Brief context");
            handler.reply = new { Stories = new[] { new Article { Date = Planner.Key(date), Url = "https://example.org/unsupported",
                Title = "示例", Summary = "摘要", Detail = "详情" } } };
            bool rejected = false;
            try { api.Brief(date, Industry, new string[0]).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("Unverified news URL");
            handler.reply = new { Topic = "采光", Question = "题目", Plan = "计划", Conditions = "条件" };
            var item = new Appointment { Id = Planner.SessionId(date), Date = Planner.Key(date),
                Start = 540, End = 600, Notes = "私人备注" };
            var exercise = api.Question(item, planner).GetAwaiter().GetResult();
            if (exercise.Industry != Industry || !handler.requestText.Contains("空间布局"))
                throw new Exception("Exercise history");
            planner.Industry = Planner.Chips;
            handler.reply = new { Feedback = "点评", FollowUp = "追问", Focus = "重点" };
            var review = api.Assess(exercise, "回答").GetAwaiter().GetResult();
            if (review.Answer != "回答" || review.Focus != "重点") throw new Exception("Review context");
            if (ModelHost.Endpoint("http://example.com/v1") != null ||
                ModelHost.Endpoint("https://example.org/v1?key=wrong") != null ||
                ModelHost.Endpoint("https://user@example.org") != null ||
                ModelHost.Endpoint("http://localhost:11434/v1/") != "http://localhost:11434/v1/chat/completions")
                throw new Exception("Endpoint validation");
            handler.chatUrl = "https://example.org/v1/chat/completions";
            api = new ModelClient("not-an-openai-key", "org/model:fast", CancellationToken.None, client,
                "https://example.org/v1/");
            handler.reply = new { Stories = new[] { new Article { Date = "1990-01-01", Url = Source,
                Title = "供应链分析", Summary = "摘要", Detail = "详情" } } };
            var digest = api.Brief(date, Industry, new string[0], "从供应链视角分析").GetAwaiter().GetResult();
            if (!handler.requestText.Contains("从供应链视角分析") || digest[0].Url != "" ||
                digest[0].Date != Planner.Key(date)) throw new Exception("Chat briefing provenance");
            planner.InterviewScope = "后端缓存一致性";
            planner.Difficulty = "资深";
            handler.reply = new { Topic = "缓存", Question = "题目", Plan = "计划", Conditions = "条件" };
            var practice = api.Question(item, planner).GetAwaiter().GetResult();
            if (practice.Scope != planner.InterviewScope || practice.Difficulty != planner.Difficulty ||
                !handler.requestText.Contains("后端缓存一致性") || !handler.requestText.Contains("资深"))
                throw new Exception("Custom interview");
            planner.Exercises[item.Id] = practice;
            planner.InterviewScope = "编译优化";
            if (planner.ExerciseFor(item.Id) != null) throw new Exception("Discard unused scope");
            practice.Draft = "已有草稿";
            if (planner.ExerciseFor(item.Id) != practice) throw new Exception("Keep a started answer");
            handler.reply = new { Feedback = "点评", FollowUp = "追问", Focus = "重点" };
            api.Assess(practice, "回答").GetAwaiter().GetResult();
            if (!handler.requestText.Contains("后端缓存一致性") || handler.requestText.Contains("编译优化"))
                throw new Exception("Original scope must follow an active exercise");
        }
        Console.WriteLine("PASS. Responses and Chat Completions, briefing sources, interview scope and review.");
    }
}
