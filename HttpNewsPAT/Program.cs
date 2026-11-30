using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using Fizzler.Systems.HtmlAgilityPack;
using HtmlAgilityPack;

namespace HttpNewsPAT
{
    class Program
    {
        /// <summary>
        /// Адрес сайта новостей техникума в локальной сети
        /// </summary>
        public static string Host = "http://10.111.20.114";

        /// <summary>
        /// Файл, в который записывается отладочная трассировка
        /// </summary>
        public static string TraceFile = "debug_trace.log";

        /// <summary>
        /// Индивидуальный сайт для парсинга — Всероссийская федерация волейбола
        /// </summary>
        public static string VolleyUrl = "https://volley.ru/?hl=en";
        public static string ServerIp = null;

        public static string LocalHost = "http://news.permaviat.ru";
        public static string LocalIp = "127.0.0.1";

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
            if (ServerIp != null)
                Debug.WriteLine($"Запросы к {Host} отправляются на IP {ServerIp}");

            Console.OutputEncoding = Encoding.UTF8;
            // Сайт volley.ru работает только по TLS 1.2
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            bool success = await RunNews();
            if (!success && args.Length == 0)
            {
                Host = LocalHost;
                ServerIp = LocalIp;
                Console.WriteLine($"Подключаемся к локальной копии сайта {Host} (OSPanel, {ServerIp})...\n");
                Debug.WriteLine($"Переход на локальную копию: {Host} через IP {ServerIp}");
                await RunNews();
            }

            string volleyHtml = await GetPage(VolleyUrl);
            ParsingVolley(volleyHtml);
            Console.Read();
        }

        public static async Task<bool> RunNews()
        {
            try
            {
                Cookie token = await SingIn("user", "user");
                if (token == null)
                {
                    Console.WriteLine("Не удалось получить токен авторизации.");
                    return true;
                }
                await AddNews(token,
                    "ВОЛЕЙБОЛ В ТЕХНИКУМЕ",
                    "Сборная техникума по волейболу провела товарищескую встречу. Запись добавлена программно из HttpNewsPAT.",
                    "https://cdn.online.volley.ru/assets/images/uploads/VLNews/01HFXXCPK54NEJ0YX6FP9R0TQX/upload-1700738632940-01HFXXCPK54NEJ0YX6FP9R0TQX-1564445899.jpg");
                string content = await GetContent(token);
                ParsingHtml(content);
                return true;
            }
            catch (HttpRequestException ex)
            {
                string message = ex.InnerException?.Message ?? ex.Message;
                Debug.WriteLine($"Ошибка обращения к {Host}: {message}");
                Console.WriteLine($"Сайт {Host} недоступен: {message}\n");
                return false;
            }
            catch (TaskCanceledException)
            {
                Debug.WriteLine($"Превышено время ожидания ответа от {Host}");
                Console.WriteLine($"Сайт {Host} не отвечает дольше {RequestTimeout.TotalSeconds} секунд.\n");
                return false;
            }
        }

        public static Uri ConnectUri(string url)
        {
            if (ServerIp == null)
                return new Uri(url);
            UriBuilder builder = new UriBuilder(url) { Host = ServerIp };
            return builder.Uri;
        }

        public static HttpRequestMessage CreateRequest(HttpMethod method, string url)
        {
            HttpRequestMessage request = new HttpRequestMessage(method, ConnectUri(url));
            if (ServerIp != null)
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
                // Создаём FormData
                FormUrlEncodedContent postData = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "login", Login },
                    { "password", Password }
                });
                HttpRequestMessage request = CreateRequest(HttpMethod.Post, url);
                request.Content = postData;
                HttpResponseMessage response = await client.SendAsync(request);
                // Выводим статус обращения
                Debug.WriteLine($"Статус выполнения: {response.StatusCode}");
                // Читаем ответ и выводим в консоль
                string responseFromServer = await response.Content.ReadAsStringAsync();
                Console.WriteLine(responseFromServer);
                return cookies.GetCookies(new Uri(url))["token"] ?? cookies.GetCookies(ConnectUri(url))["token"];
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
                // Выполняем GET-запрос
                HttpResponseMessage response = await client.SendAsync(request);
                // Выводим статус обращения
                Debug.WriteLine($"Статус выполнения: {response.StatusCode}");
                // Читаем ответ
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
                // Создаём FormData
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
            IEnumerable<HtmlNode> DivsNews = Document.Descendants(0).Where(n => n.HasClass("news"));
            Debug.WriteLine($"Найдено новостей: {DivsNews.Count()}");
            // Перебираем элементы
            foreach (HtmlNode DivNews in DivsNews)
            {
                var src = DivNews.ChildNodes[1].GetAttributeValue("src", "none");
                var name = DivNews.ChildNodes[3].InnerText;
                var description = DivNews.ChildNodes[5].InnerText;
                Console.WriteLine(name + "\n" + "Изображение: " + src + "\n" + "Описание: " + description + "\n");
            }
        }

        public static async Task<string> GetPage(string url)
        {
            Debug.WriteLine($"Выполняем запрос: {url}");
            using (HttpClient client = new HttpClient())
            {
                // Без User-Agent некоторые сайты отдают пустую страницу
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) HttpNewsPAT");
                HttpResponseMessage response = await client.GetAsync(url);
                Debug.WriteLine($"Статус выполнения: {response.StatusCode}");
                byte[] bytes = await response.Content.ReadAsByteArrayAsync();
                return Encoding.UTF8.GetString(bytes);
            }
        }

        public static void ParsingVolley(string htmlCode)
        {
            var html = new HtmlDocument();
            html.LoadHtml(htmlCode);
            var Document = html.DocumentNode;

            var cards = Document.QuerySelectorAll("a.glb-news-card").ToList();
            Debug.WriteLine($"volley.ru: найдено новостей: {cards.Count}");
            Console.WriteLine("===== Новости volley.ru =====\n");
            foreach (HtmlNode card in cards)
            {
                string title = Clean(card.QuerySelector(".glb-news-card__title")?.InnerText);
                string date = Clean(card.QuerySelector(".glb-news-card__date")?.InnerText);
                string tags = string.Join(", ", card.QuerySelectorAll(".glb-news-card__tag").Select(t => Clean(t.InnerText)));
                string src = card.QuerySelector("img.glb-news-card__img")?.GetAttributeValue("src", "none") ?? "none";
                string link = AbsoluteUrl(card.GetAttributeValue("href", ""));
                Console.WriteLine($"{date} — {title}\nТеги: {tags}\nИзображение: {src}\nСсылка: {link}\n");
            }

            var lines = Document.QuerySelectorAll("a.cnlb-line").ToList();
            Debug.WriteLine($"volley.ru: найдено соревнований: {lines.Count}");
            Console.WriteLine("===== Календарь соревнований =====\n");
            foreach (HtmlNode line in lines)
            {
                string title = Clean(line.QuerySelector(".cnlb-line__title")?.InnerText);
                string start = Clean(line.QuerySelector(".cnlb-line-date__start")?.InnerText);
                string end = Clean(line.QuerySelector(".cnlb-line-date__end")?.InnerText);
                string league = Clean(line.QuerySelector(".cnlb-line__league")?.GetAttributeValue("data-l", ""));
                string link = AbsoluteUrl(line.GetAttributeValue("href", ""));
                Console.WriteLine($"{title}\nЛига: {league}\nДаты: {start} — {end}\nСсылка: {link}\n");
            }
        }

        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = HtmlEntity.DeEntitize(text);
            return string.Join(" ", text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public static string AbsoluteUrl(string href)
        {
            if (string.IsNullOrEmpty(href)) return "";
            return new Uri(new Uri(VolleyUrl), href).ToString();
        }
    }
}
