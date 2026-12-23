namespace eOfficeChatbot.Api.Common
{
    /// <summary>Nạp file .env ở thư mục gốc repo vào biến môi trường (không ghi đè biến đã có).
    /// Nhờ vậy cả 3 service dùng chung một .env: JWT_KEY, ConnectionStrings__ChatbotDb, ...
    /// .NET không tự đọc .env nên phải gọi hàm này TRƯỚC WebApplication.CreateBuilder.</summary>
    public static class DotEnv
    {
        public static string? Load(int maxLevelsUp = 4)
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            for (var i = 0; i <= maxLevelsUp && dir != null; i++, dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, ".env");
                if (!File.Exists(path)) continue;

                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith('#')) continue;

                    var eq = line.IndexOf('=');           // chỉ tách ở dấu '=' đầu tiên (connection string có nhiều '=')
                    if (eq <= 0) continue;

                    var key = line[..eq].Trim();
                    var value = line[(eq + 1)..].Trim().TrimEnd('\r');
                    if (value.Length >= 2 &&
                        ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
                        value = value[1..^1];

                    if (Environment.GetEnvironmentVariable(key) == null)
                        Environment.SetEnvironmentVariable(key, value);
                }
                return path;
            }
            return null;
        }
    }
}
