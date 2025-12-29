using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ConsoleTetrisCSLT
{
    class Program
    {
        // ==============================
        // 1) Hằng số & cấu hình toàn cục
        // ==============================
        private const int WIDTH = 10;     // Bề rộng board
        private const int HEIGHT = 20;    // Chiều cao board
        private const string DATA_FILE = "players.csv";
        private const string BACKUP_EXT = ".bak";
        private static readonly CultureInfo CI = CultureInfo.InvariantCulture; // readonly demo

        // Kiểu dữ liệu & cấu trúc (enum/struct)
        enum PieceType { I, O, T, S, Z, J, L }
        enum Menu
        {
            Play = 1,
            Add = 2,
            Edit = 3,
            Delete = 4,
            SearchSort = 5,
            Stats = 6,
            Load = 7,
            Save = 8,
            Exit = 0
        }

        struct Cell { public bool Filled; public ConsoleColor Color; }
        struct Player
        {
            public string Name;         // string
            public int HighScore;       // int
            public int BestLines;       // int
            public int GamesPlayed;     // int
            public DateTime Updated;    // struct DateTime
            public override string ToString()
                => $"{Name} | Score={HighScore} | Lines={BestLines} | Games={GamesPlayed} | Updated={Updated:yyyy-MM-dd HH:mm}";
        }

        // ==============================
        // 2) MẢNG 1D quản lý người chơi (capacity gấp đôi khi đầy)
        // ==============================
        private static Player[] players = new Player[8];
        private static int playerCount = 0; // độ dài logic

        private static void EnsureCapacity(int min)
        {
            if (players.Length >= min) return;
            int newCap = Math.Max(min, players.Length * 2);
            var tmp = new Player[newCap];
            for (int i = 0; i < playerCount; i++) tmp[i] = players[i];
            players = tmp; // tác động bộ nhớ: cấp phát mảng mới & copy
        }

        // ==============================
        // 3) MẢNG 2D: Board Tetris
        // ==============================
        static Cell[,] board = new Cell[HEIGHT, WIDTH];
        class ActivePiece { public PieceType Type; public int Rotation; public int X; public int Y; }
        static ActivePiece piece;
        static bool gameOver = false, paused = false; // bool
        static int score = 0, linesCleared = 0;       // int
        static int level => Math.Max(1, linesCleared / 10 + 1); // biểu diễn biến & toán học

        // Hình dạng khối (4 rotation) — mỗi phần tử là offset (dx,dy)
        static readonly System.Collections.Generic.Dictionary<PieceType, (int x, int y)[][]> Shapes = new()
        {
            [PieceType.I] = new[] { new[] {(-2,0),(-1,0),(0,0),(1,0)}, new[] {(0,-1),(0,0),(0,1),(0,2)}, new[] {(-2,1),(-1,1),(0,1),(1,1)}, new[] {(1,-1),(1,0),(1,1),(1,2)} },
            [PieceType.O] = new[] { new[] {(0,0),(1,0),(0,1),(1,1)}, new[] {(0,0),(1,0),(0,1),(1,1)}, new[] {(0,0),(1,0),(0,1),(1,1)}, new[] {(0,0),(1,0),(0,1),(1,1)} },
            [PieceType.T] = new[] { new[] {(-1,0),(0,0),(1,0),(0,1)}, new[] {(0,-1),(0,0),(1,0),(0,1)}, new[] {(0,-1),(-1,0),(0,0),(1,0)}, new[] {(0,-1),(-1,0),(0,0),(0,1)} },
            [PieceType.S] = new[] { new[] {(0,0),(1,0),(-1,1),(0,1)}, new[] {(0,-1),(0,0),(1,0),(1,1)}, new[] {(0,0),(1,0),(-1,1),(0,1)}, new[] {(0,-1),(0,0),(1,0),(1,1)} },
            [PieceType.Z] = new[] { new[] {(-1,0),(0,0),(0,1),(1,1)}, new[] {(1,-1),(0,0),(1,0),(0,1)}, new[] {(-1,0),(0,0),(0,1),(1,1)}, new[] {(1,-1),(0,0),(1,0),(0,1)} },
            [PieceType.J] = new[] { new[] {(-1,0),(0,0),(1,0),(-1,1)}, new[] {(0,-1),(0,0),(0,1),(1,-1)}, new[] {(1,-1),(-1,0),(0,0),(1,0)}, new[] {(0,-1),(0,0),(0,1),(-1,1)} },
            [PieceType.L] = new[] { new[] {(-1,0),(0,0),(1,0),(1,1)}, new[] {(0,-1),(0,0),(0,1),(1,1)}, new[] {(-1,-1),(-1,0),(0,0),(1,0)}, new[] {(-1,-1),(0,-1),(0,0),(0,1)} }
        };

        static ConsoleColor ColorFor(PieceType t) => t switch
        {
            PieceType.I => ConsoleColor.Cyan,
            PieceType.O => ConsoleColor.Yellow,
            PieceType.T => ConsoleColor.Magenta,
            PieceType.S => ConsoleColor.Green,
            PieceType.Z => ConsoleColor.Red,
            PieceType.J => ConsoleColor.Blue,
            _ => ConsoleColor.DarkYellow
        };

        static int FallDelayForLevel(int lvl)
        {
            // double demo
            double delay = 700 * Math.Pow(0.93, lvl - 1);
            return Math.Max(70, (int)delay);
        }

        static void ResetBoard()
        {
            for (int y = 0; y < HEIGHT; y++)
                for (int x = 0; x < WIDTH; x++)
                    board[y, x] = new Cell { Filled = false, Color = ConsoleColor.Black };
        }

        static void SpawnNewPiece()
        {
            var rng = new Random();
            piece = new ActivePiece { Type = (PieceType)rng.Next(0, 7), Rotation = 0, X = WIDTH / 2, Y = 1 };
        }

        static System.Collections.Generic.IEnumerable<(int x, int y)> GetBlocks(PieceType t, int rot)
        {
            foreach (var (dx, dy) in Shapes[t][rot]) yield return (dx, dy);
        }

        static bool IsValid(ActivePiece p, int dx, int dy, int nextRot)
        {
            foreach (var (ox, oy) in GetBlocks(p.Type, nextRot))
            {
                int x = p.X + dx + ox;
                int y = p.Y + dy + oy;
                if (x < 0 || x >= WIDTH || y < 0 || y >= HEIGHT) return false;
                if (board[y, x].Filled) return false;
            }
            return true;
        }

        static bool TryMove(int dx, int dy)
        {
            if (IsValid(piece, dx, dy, piece.Rotation)) { piece.X += dx; piece.Y += dy; return true; }
            return false;
        }

        static void TryRotate(int dir)
        {
            int r = ((piece.Rotation + dir) % 4 + 4) % 4;
            int[] kicks = { 0, -1, 1, -2, 2 };
            foreach (int k in kicks)
                if (IsValid(piece, k, 0, r)) { piece.X += k; piece.Rotation = r; return; }
        }

        static void LockPiece()
        {
            var col = ColorFor(piece.Type);
            foreach (var (ox, oy) in GetBlocks(piece.Type, piece.Rotation))
            {
                int x = piece.X + ox, y = piece.Y + oy;
                if (y >= 0 && y < HEIGHT && x >= 0 && x < WIDTH)
                    board[y, x] = new Cell { Filled = true, Color = col };
            }
        }

        static int ClearLines()
        {
            int cleared = 0;
            for (int y = HEIGHT - 1; y >= 0; y--)
            {
                bool full = true;
                for (int x = 0; x < WIDTH; x++) if (!board[y, x].Filled) { full = false; break; }
                if (full)
                {
                    cleared++;
                    for (int yy = y; yy > 0; yy--)
                        for (int x = 0; x < WIDTH; x++) board[yy, x] = board[yy - 1, x];
                    for (int x = 0; x < WIDTH; x++) board[0, x] = new Cell { Filled = false, Color = ConsoleColor.Black };
                    y++;
                }
            }
            return cleared;
        }

        static void DrawAll()
        {
            Console.SetCursorPosition(0, 0);
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine("====== TETRIS — Esc về menu ======");
            Console.WriteLine($"Score: {score}  Lines: {linesCleared}  Level: {level}  {(paused ? "[PAUSED]" : "")}\n");

            for (int y = 0; y < HEIGHT; y++)
            {
                Console.Write("║");
                for (int x = 0; x < WIDTH; x++)
                {
                    bool falling = false; ConsoleColor c = ConsoleColor.Black;
                    foreach (var (ox, oy) in GetBlocks(piece.Type, piece.Rotation))
                        if (piece.X + ox == x && piece.Y + oy == y) { falling = true; c = ColorFor(piece.Type); break; }

                    if (falling || board[y, x].Filled)
                    {
                        Console.BackgroundColor = falling ? c : board[y, x].Color;
                        Console.Write("  ");
                        Console.ResetColor();
                    }
                    else Console.Write("  ");
                }
                Console.WriteLine("║");
            }
            Console.WriteLine("╚" + new string('═', WIDTH * 2) + "╝");
            Console.ResetColor();
        }

        static void HandleInput()
        {
            while (Console.KeyAvailable)
            {
                var k = Console.ReadKey(true).Key;
                if (k == ConsoleKey.Escape) { gameOver = true; return; }
                if (k == ConsoleKey.P) { paused = !paused; DrawAll(); continue; }
                if (paused) continue;
                switch (k)
                {
                    case ConsoleKey.A: TryMove(-1, 0); DrawAll(); break;
                    case ConsoleKey.D: TryMove(1, 0); DrawAll(); break;
                    case ConsoleKey.S: if (TryMove(0, 1)) score += 1; DrawAll(); break;
                    case ConsoleKey.W: TryRotate(+1); DrawAll(); break;
                    case ConsoleKey.Spacebar:
                        int dist = 0; while (TryMove(0, 1)) { dist++; }
                        score += 2 * dist; LockPiece();
                        int cl = ClearLines();
                        if (cl > 0)
                        {
                            linesCleared += cl;
                            score += cl switch { 1 => 100 * level, 2 => 300 * level, 3 => 500 * level, 4 => 800 * level, _ => 50 * cl * level };
                        }
                        SpawnNewPiece(); if (!IsValid(piece, 0, 0, piece.Rotation)) gameOver = true; DrawAll();
                        break;
                }
            }
        }

        static void Play()
        {
            Console.Clear(); Console.CursorVisible = false;
            score = 0; linesCleared = 0; gameOver = false; paused = false;
            ResetBoard(); SpawnNewPiece(); var last = DateTime.Now; DrawAll();
            while (!gameOver)
            {
                int delay = FallDelayForLevel(level);
                HandleInput();
                if (!paused && (DateTime.Now - last).TotalMilliseconds >= delay)
                {
                    last = DateTime.Now;
                    if (!TryMove(0, 1))
                    {
                        LockPiece(); int cl = ClearLines();
                        if (cl > 0)
                        {
                            linesCleared += cl;
                            score += cl switch { 1 => 100 * level, 2 => 300 * level, 3 => 500 * level, 4 => 800 * level, _ => 50 * cl * level };
                        }
                        SpawnNewPiece(); if (!IsValid(piece, 0, 0, piece.Rotation)) gameOver = true;
                    }
                    DrawAll();
                }
                System.Threading.Thread.Sleep(1);
            }
            Console.SetCursorPosition(0, HEIGHT + 4);
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine("\nGame Over! Nhấn phím bất kỳ..."); Console.ReadKey(true);
            Console.CursorVisible = true;

            Console.Write("Nhập tên để lưu điểm (Enter bỏ qua): ");
            var name = Console.ReadLine()?.Trim();
            if (!string.IsNullOrEmpty(name)) SaveGameResult(name!, score, linesCleared);
        }

        // ==============================
        // 4) QUẢN LÝ NGƯỜI CHƠI (CRUD + thuật toán)
        // ==============================
        // Overloading: thêm theo tên, hoặc tên + điểm + lines
        static void AddPlayer(string name) => AddPlayer(name, 0, 0);
        static void AddPlayer(string name, int score, int lines)
        {
            if (string.IsNullOrWhiteSpace(name)) { Console.WriteLine("Tên không được rỗng."); return; }
            if (playerCount == players.Length) EnsureCapacity(playerCount + 1);
            players[playerCount++] = new Player { Name = name.Trim(), HighScore = score, BestLines = lines, GamesPlayed = 0, Updated = DateTime.Now };
            Console.WriteLine("Đã thêm.");
        }

        // ref/out demo: trả về số trường đã đổi qua ref
        static bool TryEditPlayer(int index, string? newName, int? newScore, int? newLines, ref int changed)
        {
            changed = 0; if (index < 0 || index >= playerCount) return false;
            var p = players[index];
            if (!string.IsNullOrWhiteSpace(newName)) { p.Name = newName!.Trim(); changed++; }
            if (newScore.HasValue) { p.HighScore = newScore.Value; changed++; }
            if (newLines.HasValue) { p.BestLines = newLines.Value; changed++; }
            if (changed > 0) { p.Updated = DateTime.Now; }
            players[index] = p; return true;
        }

        static bool DeleteByName(string name)
        {
            int idx = LinearSearchByName(name); if (idx < 0) return false;
            for (int i = idx + 1; i < playerCount; i++) players[i - 1] = players[i];
            playerCount--; return true;
        }

        // ===== Thuật toán tìm kiếm: Linear + Binary =====
        static int LinearSearchByName(string name)
        {
            for (int i = 0; i < playerCount; i++)
                if (string.Equals(players[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        // Yêu cầu Binary Search: cần mảng đã sort theo tên A→Z
        static int BinarySearchByName(string name)
        {
            int lo = 0, hi = playerCount - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                int cmp = string.Compare(players[mid].Name, name, StringComparison.OrdinalIgnoreCase);
                if (cmp == 0) return mid; if (cmp < 0) lo = mid + 1; else hi = mid - 1;
            }
            return -1;
        }

        // ===== Thuật toán sắp xếp: QuickSort (score ↓) + SelectionSort (name ↑) =====
        static void QuickSortByScoreDesc(int l, int r)
        {
            int i = l, j = r; int pivot = players[(l + r) / 2].HighScore;
            while (i <= j)
            {
                while (players[i].HighScore > pivot) i++;
                while (players[j].HighScore < pivot) j--;
                if (i <= j) { var t = players[i]; players[i] = players[j]; players[j] = t; i++; j--; }
            }
            if (l < j) QuickSortByScoreDesc(l, j);
            if (i < r) QuickSortByScoreDesc(i, r);
        }

        static void SelectionSortByNameAsc()
        {
            for (int i = 0; i < playerCount - 1; i++)
            {
                int minIdx = i;
                for (int j = i + 1; j < playerCount; j++)
                    if (string.Compare(players[j].Name, players[minIdx].Name, StringComparison.OrdinalIgnoreCase) < 0)
                        minIdx = j;
                if (minIdx != i) { var t = players[i]; players[i] = players[minIdx]; players[minIdx] = t; }
            }
        }

        // Thống kê: ref/out
        static void ComputeStats(ref int total, out int maxScore, out double avgScore, out int sumLines)
        {
            total = playerCount; maxScore = 0; long sum = 0; sumLines = 0;
            for (int i = 0; i < playerCount; i++)
            {
                if (players[i].HighScore > maxScore) maxScore = players[i].HighScore;
                sum += players[i].HighScore; sumLines += players[i].BestLines;
            }
            avgScore = playerCount == 0 ? 0.0 : (double)sum / playerCount;
        }

        // In danh sách (tham số mặc định)
        static void PrintPlayers(string title = "Danh sách người chơi")
        {
            Console.WriteLine("\n== " + title + " ==");
            if (playerCount == 0) { Console.WriteLine("(Trống)"); return; }
            for (int i = 0; i < playerCount; i++) Console.WriteLine($"[{i}] {players[i]}");
        }

        // Sau ván chơi: cập nhật hồ sơ hoặc thêm mới
        static void SaveGameResult(string name, int newScore, int newLines)
        {
            int idx = LinearSearchByName(name);
            if (idx < 0) { AddPlayer(name, newScore, newLines); players[playerCount - 1].GamesPlayed = 1; return; }
            var p = players[idx]; if (newScore > p.HighScore) p.HighScore = newScore; if (newLines > p.BestLines) p.BestLines = newLines;
            p.GamesPlayed += 1; p.Updated = DateTime.Now; players[idx] = p;
            Console.WriteLine("Đã lưu điểm.");
        }

        // ==============================
        // 5) FILE I/O (CSV, try-catch, backup .bak)
        // ==============================
        static void SaveCsv(string? path = null)
        {
            string target = string.IsNullOrWhiteSpace(path) ? DATA_FILE : path!;
            try
            {
                if (File.Exists(target)) File.Copy(target, target + BACKUP_EXT, true); // backup
                using var sw = new StreamWriter(target, false, Encoding.UTF8);
                sw.WriteLine("Name,HighScore,BestLines,GamesPlayed,Updated"); // header rõ ràng
                for (int i = 0; i < playerCount; i++)
                {
                    var p = players[i];
                    sw.WriteLine($"{Escape(p.Name)},{p.HighScore},{p.BestLines},{p.GamesPlayed},{p.Updated.ToString("o", CI)}");
                }
                Console.WriteLine($"Đã lưu {playerCount} người chơi vào '{target}'.");
            }
            catch (Exception ex) { Console.WriteLine("[Lỗi] Lưu thất bại: " + ex.Message); }
        }

        static void LoadCsv(string? path = null)
        {
            string src = string.IsNullOrWhiteSpace(path) ? DATA_FILE : path!;
            if (!File.Exists(src)) { Console.WriteLine($"Không thấy '{src}'. Bắt đầu dữ liệu trống."); return; }
            try
            {
                using var sr = new StreamReader(src, Encoding.UTF8);
                string? header = sr.ReadLine(); // bỏ header
                playerCount = 0;
                while (!sr.EndOfStream)
                {
                    string? line = sr.ReadLine(); if (string.IsNullOrWhiteSpace(line)) continue;
                    if (TryParsePlayer(line, out var p)) { EnsureCapacity(playerCount + 1); players[playerCount++] = p; }
                }
                Console.WriteLine($"Đã tải {playerCount} người chơi từ '{src}'.");
            }
            catch (Exception ex) { Console.WriteLine("[Lỗi] Tải thất bại: " + ex.Message); }
        }

        // CSV helpers (không trick, tách rõ)
        static string Escape(string s) => s.Contains(',') ? '"' + s.Replace("\"", "\"\"") + '"' : s;
        static string Unescape(string s)
        {
            s = s.Trim();
            if (s.StartsWith('"') && s.EndsWith('"')) s = s[1..^1].Replace("\"\"", "\"");
            return s;
        }
        static string[] SplitCsv(string line)
        {
            var list = new List<string>(); var sb = new StringBuilder(); bool inQ = false;
            foreach (char ch in line)
            {
                if (ch == '"') { inQ = !inQ; continue; }
                if (ch == ',' && !inQ) { list.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(ch);
            }
            list.Add(sb.ToString()); return list.ToArray();
        }
        static bool TryParsePlayer(string csv, out Player p)
        {
            p = default; var parts = SplitCsv(csv); if (parts.Length < 4) return false;
            string name = Unescape(parts[0]);
            if (!int.TryParse(parts[1], NumberStyles.Integer, CI, out int sc)) return false;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CI, out int ln)) return false;
            int games = 0; DateTime dt = DateTime.Now;
            if (parts.Length >= 5)
            {
                int.TryParse(parts[3], NumberStyles.Integer, CI, out games);
                DateTime.TryParse(parts[4], null, System.Globalization.DateTimeStyles.RoundtripKind, out dt);
            }
            p = new Player { Name = name, HighScore = sc, BestLines = ln, GamesPlayed = games, Updated = dt };
            return true;
        }

        // ==============================
        // 6) MENU CONSOLE (đáp ứng chức năng tối thiểu)
        // ==============================
        static void ShowMenu()
        {
            Console.WriteLine("\n========= MAIN MENU =========");
            Console.WriteLine("1. Chơi Tetris");
            Console.WriteLine("2. Thêm người chơi");
            Console.WriteLine("3. Sửa người chơi");
            Console.WriteLine("4. Xóa người chơi");
            Console.WriteLine("5. Tìm kiếm & Sắp xếp");
            Console.WriteLine("6. Thống kê");
            Console.WriteLine("7. Đọc từ file");
            Console.WriteLine("8. Lưu ra file");
            Console.WriteLine("0. Thoát");
            Console.Write("Chọn: ");
        }

        static void SubMenuSearchSort()
        {
            Console.WriteLine("\n-- Search & Sort --");
            Console.WriteLine("1) Sắp xếp theo điểm (QuickSort ↓)");
            Console.WriteLine("2) Sắp xếp theo tên (SelectionSort A→Z)");
            Console.WriteLine("3) Tìm kiếm tuyến tính theo tên");
            Console.WriteLine("4) Tìm kiếm nhị phân theo tên (cần đã sort tên)");
            Console.Write("Chọn: ");
            var c = Console.ReadLine();
            switch (c)
            {
                case "1": if (playerCount > 1) QuickSortByScoreDesc(0, playerCount - 1); Console.WriteLine("Đã sắp xếp theo điểm ↓."); break;
                case "2": SelectionSortByNameAsc(); Console.WriteLine("Đã sắp xếp theo tên A→Z."); break;
                case "3":
                    Console.Write("Nhập tên: "); var n1 = Console.ReadLine() ?? "";
                    int i1 = LinearSearchByName(n1); Console.WriteLine(i1 >= 0 ? $"[{i1}] {players[i1]}" : "Không tìm thấy.");
                    break;
                case "4":
                    Console.Write("Nhập tên: "); var n2 = Console.ReadLine() ?? "";
                    int i2 = BinarySearchByName(n2); Console.WriteLine(i2 >= 0 ? $"[{i2}] {players[i2]}" : "Không tìm thấy.");
                    break;
            }
        }

        static void SubMenuEdit()
        {
            Console.Write("Nhập tên chính xác để sửa: ");
            var en = Console.ReadLine(); int idx = LinearSearchByName(en ?? string.Empty);
            if (idx < 0) { Console.WriteLine("Không tìm thấy."); return; }
            Console.Write("Tên mới (trống = bỏ qua): "); string? nn = Console.ReadLine();
            Console.Write("Score mới (trống = bỏ qua): "); string? ns = Console.ReadLine();
            Console.Write("Lines mới (trống = bỏ qua): "); string? nl = Console.ReadLine();
            int? s = int.TryParse(ns, out int _s) ? _s : (int?)null;
            int? l = int.TryParse(nl, out int _l) ? _l : (int?)null;
            int changed = 0; if (TryEditPlayer(idx, nn, s, l, ref changed)) Console.WriteLine($"Đã sửa {changed} trường.");
        }

        static void SubMenuDelete()
        {
            Console.Write("Nhập tên chính xác để xóa: "); var dn = Console.ReadLine();
            Console.WriteLine(DeleteByName(dn ?? string.Empty) ? "Đã xóa." : "Không tìm thấy.");
        }

        static void SubMenuAdd()
        {
            Console.Write("Name: "); var n = Console.ReadLine(); AddPlayer(n ?? string.Empty);
        }

        static void SubMenuStats()
        {
            int total = 0; ComputeStats(ref total, out int maxScore, out double avgScore, out int totalLines);
            Console.WriteLine($"Total players = {total}, Max Score = {maxScore}, Avg Score = {avgScore:F2}, Total Best Lines = {totalLines}");
        }

        // ==============================
        // 7) MAIN
        // ==============================
        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8; Console.Clear();
            if (File.Exists(DATA_FILE)) LoadCsv(); else Console.WriteLine("(Gợi ý) Chưa có players.csv, hãy chọn 7 để Load hoặc 2 để thêm dữ liệu.");
            while (true)
            {
                PrintPlayers("Danh sách hiện tại"); ShowMenu();
                if (!int.TryParse(Console.ReadLine(), out int c)) { Console.WriteLine("Vui lòng nhập số."); continue; }
                switch ((Menu)c)
                {
                    case Menu.Play: Play(); break;
                    case Menu.Add: SubMenuAdd(); break;
                    case Menu.Edit: SubMenuEdit(); break;
                    case Menu.Delete: SubMenuDelete(); break;
                    case Menu.SearchSort: SubMenuSearchSort(); break;
                    case Menu.Stats: SubMenuStats(); break;
                    case Menu.Load:
                        Console.Write("Đường dẫn (trống = players.csv): "); var lp = Console.ReadLine();
                        LoadCsv(string.IsNullOrWhiteSpace(lp) ? null : lp); break;
                    case Menu.Save:
                        Console.Write("Đường dẫn (trống = players.csv): "); var sp = Console.ReadLine();
                        SaveCsv(string.IsNullOrWhiteSpace(sp) ? null : sp); break;
                    case Menu.Exit: Console.WriteLine("Tạm biệt!"); return;
                    default: Console.WriteLine("Lựa chọn không hợp lệ."); break;
                }
            }
        }
    }
}

