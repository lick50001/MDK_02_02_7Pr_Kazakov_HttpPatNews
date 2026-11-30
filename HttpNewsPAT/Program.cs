using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using HtmlAgilityPack;

namespace HttpNewsPAT
{
    class Program
    {
        public static string Host = "http://news.permaviat.ru";
        public static string ServerIp = "127.0.0.1";
        public static string TraceFile = "debug_trace.log";
        public static TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

        static async Task Main(string[] args)
        {
            if (args.Length > 0)
                Host = args[0].TrimEnd('/');
            if (args.Length > 1)
                ServerIp = args[1];

            Trace.Listeners.Add(new TextWriterTraceListener(TraceFile));
            Trace.AutoFlush = true;
            Debug.WriteLine($"===== Запуск приложения {DateTime.Now} =====");

            Console.OutputEncoding = Encoding.UTF8;

            await RunNews();

            Console.WriteLine("Нажмите Enter для выхода...");
            Console.ReadLine();
        }

        public static async Task<bool> RunNews()
        {
            try
            {
                Cookie token = await SingIn("admin", "admin");
                if (token == null)
                {
                    Console.WriteLine("Не удалось получить токен авторизации.");
                    return false;
                }

                await AddNews(token,
                    "НОВОСТЬ ТЕХНИКУМА",
                    "Запись добавлена программно из приложения HttpNewsPAT.",
                    "https://www.permaviat.ru/_res/news/1189img.jpg");

                string content = await GetContent(token);
                ParsingHtml(content);
                return true;
            }
            catch (Exception ex)
            {
                string message = ex.InnerException?.Message ?? ex.Message;
                Debug.WriteLine($"Ошибка: {message}");
                Console.WriteLine($"Ошибка: {message}\n");
                return false;
            }
        }

        public static Uri ConnectUri(string url)
        {
            if (string.IsNullOrEmpty(ServerIp))
                return new Uri(url);
            UriBuilder builder = new UriBuilder(url) { Host = ServerIp };
            return builder.Uri;
        }

        public static HttpRequestMessage CreateRequest(HttpMethod method, string url)
        {
            HttpRequestMessage request = new HttpRequestMessage(method, ConnectUri(url));
            if (!string.IsNullOrEmpty(ServerIp))
                request.Headers.Host = new Uri(url).Authority;
            return request;
        }

        public static async Task<Cookie> SingIn(string Login, string Password)
        {
            string url = $"{Host}/ajax/login.php";
            Debug.WriteLine($"Выполняем запрос: {url}");
            CookieContainer cookies = new CookieContainer();
            using (HttpClientHandler handler = new HttpClientHandler { CookieContainer = cookies })
            using (HttpClient client = new HttpClient(handler) { Timeout = RequestTimeout })
            {
                FormUrlEncodedContent postData = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "login", Login },
                    { "password", Password }
                });
                HttpRequestMessage request = CreateRequest(HttpMethod.Post, url);
                request.Content = postData;
                HttpResponseMessage response = await client.SendAsync(request);
                Debug.WriteLine($"Статус выполнения: {response.StatusCode}");

                string responseFromServer = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Ответ login.php ({(int)response.StatusCode}): {responseFromServer}");

                Cookie token = cookies.GetCookies(new Uri(url))["token"]
                            ?? cookies.GetCookies(ConnectUri(url))["token"];

                if (token == null && response.Headers.TryGetValues("Set-Cookie", out var setCookies))
                {
                    foreach (string header in setCookies)
                    {
                        string pair = header.Split(';')[0];
                        int eq = pair.IndexOf('=');
                        if (eq > 0)
                        {
                            string name = pair.Substring(0, eq).Trim();
                            string value = pair.Substring(eq + 1).Trim();
                            if (name == "token")
                                return new Cookie(name, value);
                        }
                    }
                }

                return token;
            }
        }

        public static async Task<string> GetContent(Cookie Token)
        {
            string url = $"{Host}/main";
            Debug.WriteLine($"Выполняем запрос: {url}");
            using (HttpClientHandler handler = new HttpClientHandler { UseCookies = false })
            using (HttpClient client = new HttpClient(handler) { Timeout = RequestTimeout })
            {
                HttpRequestMessage request = CreateRequest(HttpMethod.Get, url);
                request.Headers.Add("Cookie", $"{Token.Name}={Token.Value}");
                HttpResponseMessage response = await client.SendAsync(request);
                Debug.WriteLine($"Статус выполнения: {response.StatusCode}");
                return await response.Content.ReadAsStringAsync();
            }
        }

        public static async Task<string> AddNews(Cookie Token, string Name, string Description, string Src)
        {
            string url = $"{Host}/ajax/add.php";
            Debug.WriteLine($"Выполняем запрос: {url}");
            using (HttpClientHandler handler = new HttpClientHandler { UseCookies = false })
            using (HttpClient client = new HttpClient(handler) { Timeout = RequestTimeout })
            {
                FormUrlEncodedContent postData = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "name", Name },
                    { "description", Description },
                    { "src", Src }
                });
                HttpRequestMessage request = CreateRequest(HttpMethod.Post, url);
                request.Headers.Add("Cookie", $"{Token.Name}={Token.Value}");
                request.Content = postData;
                HttpResponseMessage response = await client.SendAsync(request);
                Debug.WriteLine($"Статус выполнения: {response.StatusCode}");
                string responseFromServer = await response.Content.ReadAsStringAsync();
                Console.WriteLine(response.IsSuccessStatusCode
                    ? $"Запись «{Name}» добавлена.\n"
                    : $"Не удалось добавить запись: {(int)response.StatusCode} {response.ReasonPhrase}\n");
                return responseFromServer;
            }
        }

        public static void ParsingHtml(string htmlCode)
        {
            var html = new HtmlDocument();
            html.LoadHtml(htmlCode);
            var Document = html.DocumentNode;
            var DivsNews = Document.Descendants(0).Where(n => n.HasClass("news")).ToList();
            Debug.WriteLine($"Найдено новостей: {DivsNews.Count}");
            Console.WriteLine($"Найдено новостей: {DivsNews.Count}\n");

            foreach (HtmlNode DivNews in DivsNews)
            {
                var src = DivNews.SelectSingleNode(".//img")?.GetAttributeValue("src", "none") ?? "none";
                var name = DivNews.ChildNodes.Count > 3 ? DivNews.ChildNodes[3].InnerText.Trim() : "";
                var description = DivNews.ChildNodes.Count > 5 ? DivNews.ChildNodes[5].InnerText.Trim() : "";
                Console.WriteLine($"{name}\nИзображение: {src}\nОписание: {description}\n");
            }
        }
    }
}