using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZipPuzzle
{
    public class ZipLevel
    {
        public int LevelNumber { get; }
        public int Rows { get; }
        public int Columns { get; }
        public int TotalCells => Rows * Columns;
        private readonly int[] cells;

        public ZipLevel(int levelNumber, int rows, int columns, int[] cells)
        {
            LevelNumber = levelNumber;
            Rows = rows;
            Columns = columns;
            this.cells = cells;
        }

        public bool InBounds(int x, int y) => x >= 0 && x < Columns && y >= 0 && y < Rows;
        public bool InBounds(Vector2Int pos) => InBounds(pos.x, pos.y);

        public int GetNumber(int x, int y) => InBounds(x, y) ? cells[y * Columns + x] : 0;
        public int GetNumber(Vector2Int pos) => GetNumber(pos.x, pos.y);

        public bool TryValidate(out int maxNumber, out Vector2Int startPos, out Vector2Int endPos, out string error)
        {
            maxNumber = 0;
            startPos = default;
            endPos = default;

            if (Rows < 2 || Columns < 2)
            {
                error = "Grid must be at least 2x2.";
                return false;
            }

            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] > maxNumber) maxNumber = cells[i];
            }

            if (maxNumber < 2)
            {
                error = "Level needs at least numbers 1 and 2.";
                return false;
            }

            bool[] seen = new bool[maxNumber + 1];
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Columns; x++)
                {
                    int val = GetNumber(x, y);
                    if (val <= 0) continue;

                    if (seen[val])
                    {
                        error = $"Duplicate number {val}.";
                        return false;
                    }

                    seen[val] = true;
                    if (val == 1) startPos = new Vector2Int(x, y);
                    if (val == maxNumber) endPos = new Vector2Int(x, y);
                }
            }

            for (int n = 1; n <= maxNumber; n++)
            {
                if (!seen[n])
                {
                    error = $"Missing number {n} (must be 1..{maxNumber}).";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }
    }

    public static class ZipSolver
    {
        private static readonly Vector2Int[] Directions =
        {
            new Vector2Int(1, 0),
            new Vector2Int(-1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(0, -1)
        };

        public static List<ZipLevel> ParseLevels(string rawText)
        {
            List<ZipLevel> levels = new List<ZipLevel>();
            if (string.IsNullOrWhiteSpace(rawText)) return levels;

            string[] lines = rawText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<int[]> currentRows = new List<int[]>();
            int expectedCols = -1;

            void FlushCurrentLevel()
            {
                if (currentRows.Count == 0) return;

                int levelNum = levels.Count + 1;
                int rows = currentRows.Count;
                int cols = expectedCols;
                int[] flat = new int[rows * cols];

                for (int y = 0; y < rows; y++)
                {
                    for (int x = 0; x < cols; x++)
                    {
                        flat[y * cols + x] = currentRows[y][x];
                    }
                }

                levels.Add(new ZipLevel(levelNum, rows, cols, flat));
                currentRows.Clear();
                expectedCols = -1;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    FlushCurrentLevel();
                    continue;
                }

                if (trimmed.StartsWith("#") || trimmed.StartsWith("//"))
                {
                    continue;
                }

                string[] tokens = trimmed.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                int[] rowValues = new int[tokens.Length];

                for (int c = 0; c < tokens.Length; c++)
                {
                    string tok = tokens[c];
                    if (tok == "." || tok == "-" || tok == "_")
                    {
                        rowValues[c] = 0;
                    }
                    else if (int.TryParse(tok, out int parsed) && parsed >= 0)
                    {
                        rowValues[c] = parsed;
                    }
                    else
                    {
                        Debug.LogError($"levels.txt parse error on line {i + 1}: unknown token '{tok}'.");
                        rowValues[c] = 0;
                    }
                }

                if (expectedCols < 0)
                {
                    expectedCols = rowValues.Length;
                }
                else if (rowValues.Length != expectedCols)
                {
                    Debug.LogError($"levels.txt Level {levels.Count + 1} line {i + 1}: expected {expectedCols} columns, found {rowValues.Length}.");
                    continue;
                }

                currentRows.Add(rowValues);
            }

            FlushCurrentLevel();
            return levels;
        }

        public static bool TrySolve(ZipLevel level, out List<Vector2Int> solution, int maxStates = 300000)
        {
            solution = null;
            if (level == null || !level.TryValidate(out _, out Vector2Int startPos, out _, out _))
            {
                return false;
            }
            return TrySolveFromPrefix(level, new[] { startPos }, out solution, maxStates);
        }

        public static bool TryGetHintResult(
            ZipLevel level,
            IReadOnlyList<Vector2Int> currentPath,
            out List<Vector2Int> resultingPath,
            int maxStates = 300000)
        {
            resultingPath = null;
            if (level == null || !level.TryValidate(out _, out Vector2Int startPos, out _, out _))
            {
                return false;
            }

            if (currentPath == null || currentPath.Count == 0)
            {
                if (!TrySolveFromPrefix(level, new[] { startPos }, out List<Vector2Int> fullSolution, maxStates))
                {
                    return false;
                }

                resultingPath = new List<Vector2Int>(2) { fullSolution[0] };
                if (fullSolution.Count > 1) resultingPath.Add(fullSolution[1]);
                return true;
            }

            List<Vector2Int> prefix = new List<Vector2Int>(currentPath.Count);
            for (int len = currentPath.Count; len >= 1; len--)
            {
                prefix.Clear();
                for (int i = 0; i < len; i++) prefix.Add(currentPath[i]);

                if (TrySolveFromPrefix(level, prefix, out List<Vector2Int> fullSolution, maxStates))
                {
                    resultingPath = new List<Vector2Int>(prefix);
                    if (len < fullSolution.Count) resultingPath.Add(fullSolution[len]);
                    return true;
                }
            }

            return false;
        }

        public static bool TrySolveFromPrefix(
            ZipLevel level,
            IReadOnlyList<Vector2Int> prefix,
            out List<Vector2Int> solution,
            int maxStates = 300000)
        {
            solution = null;
            if (level == null || prefix == null || prefix.Count == 0) return false;
            if (!level.TryValidate(out int maxNumber, out Vector2Int startPos, out Vector2Int endPos, out _)) return false;

            int rows = level.Rows;
            int cols = level.Columns;
            int totalCells = level.TotalCells;
            if (prefix.Count > totalCells || prefix[0] != startPos) return false;

            bool[] visited = new bool[totalCells];
            List<Vector2Int> path = new List<Vector2Int>(totalCells);
            int nextExpected = 2;

            for (int i = 0; i < prefix.Count; i++)
            {
                Vector2Int cell = prefix[i];
                if (!level.InBounds(cell)) return false;

                int flatIdx = cell.y * cols + cell.x;
                if (visited[flatIdx]) return false;

                if (i > 0)
                {
                    Vector2Int prev = prefix[i - 1];
                    if (Mathf.Abs(cell.x - prev.x) + Mathf.Abs(cell.y - prev.y) != 1) return false;

                    int num = level.GetNumber(cell);
                    if (num > 0)
                    {
                        if (num != nextExpected) return false;
                        if (num == maxNumber && i + 1 < totalCells) return false;
                        nextExpected++;
                    }
                }

                visited[flatIdx] = true;
                path.Add(cell);
            }

            if (path.Count == totalCells)
            {
                if (path[path.Count - 1] == endPos && nextExpected > maxNumber)
                {
                    solution = path;
                    return true;
                }
                return false;
            }

            SolverContext ctx = new SolverContext
            {
                Level = level,
                Rows = rows,
                Cols = cols,
                TotalCells = totalCells,
                MaxNumber = maxNumber,
                EndPos = endPos,
                Visited = visited,
                Path = path,
                MaxStates = maxStates,
                BfsQueue = new int[totalCells],
                BfsSeen = new int[totalCells],
                CandidateBuffer = new Vector2Int[(totalCells + 1) * 4],
                CandidateScoreBuffer = new int[(totalCells + 1) * 4]
            };

            if (Search(ref ctx, nextExpected))
            {
                solution = path;
                return true;
            }

            return false;
        }

        private struct SolverContext
        {
            public ZipLevel Level;
            public int Rows;
            public int Cols;
            public int TotalCells;
            public int MaxNumber;
            public Vector2Int EndPos;
            public bool[] Visited;
            public List<Vector2Int> Path;
            public int StatesVisited;
            public int MaxStates;
            public int[] BfsQueue;
            public int[] BfsSeen;
            public int BfsToken;
            public Vector2Int[] CandidateBuffer;
            public int[] CandidateScoreBuffer;
        }

        private static bool Search(ref SolverContext ctx, int nextExpected)
        {
            if (ctx.StatesVisited >= ctx.MaxStates) return false;
            ctx.StatesVisited++;

            int visitedCount = ctx.Path.Count;
            Vector2Int current = ctx.Path[visitedCount - 1];

            if (visitedCount == ctx.TotalCells - 1)
            {
                if (nextExpected == ctx.MaxNumber && IsAdjacent(current, ctx.EndPos) && !IsVisited(ref ctx, ctx.EndPos))
                {
                    ctx.Path.Add(ctx.EndPos);
                    return true;
                }
                return false;
            }

            if (!CheckTopologyAndFindForced(ref ctx, current, visitedCount, out Vector2Int forcedCell, out bool hasForced))
            {
                return false;
            }

            if (hasForced)
            {
                return TryExpandNeighbor(ref ctx, current, forcedCell, nextExpected);
            }

            int bufBase = visitedCount * 4;
            Vector2Int[] candidates = ctx.CandidateBuffer;
            int[] candidateScores = ctx.CandidateScoreBuffer;
            int candidateCount = 0;

            for (int d = 0; d < 4; d++)
            {
                Vector2Int next = current + Directions[d];
                if (!ctx.Level.InBounds(next) || IsVisited(ref ctx, next) || next == ctx.EndPos) continue;

                int num = ctx.Level.GetNumber(next);
                if (num > 0 && num != nextExpected) continue;

                int score = CountOpenNeighbors(ref ctx, next) * 2 - (num == nextExpected ? 1 : 0);
                candidates[bufBase + candidateCount] = next;
                candidateScores[bufBase + candidateCount] = score;
                candidateCount++;
            }

            for (int i = 1; i < candidateCount; i++)
            {
                Vector2Int keyPos = candidates[bufBase + i];
                int keyScore = candidateScores[bufBase + i];
                int j = i - 1;
                while (j >= 0 && candidateScores[bufBase + j] > keyScore)
                {
                    candidates[bufBase + j + 1] = candidates[bufBase + j];
                    candidateScores[bufBase + j + 1] = candidateScores[bufBase + j];
                    j--;
                }
                candidates[bufBase + j + 1] = keyPos;
                candidateScores[bufBase + j + 1] = keyScore;
            }

            for (int i = 0; i < candidateCount; i++)
            {
                if (TryExpandNeighbor(ref ctx, current, candidates[bufBase + i], nextExpected)) return true;
            }

            return false;
        }

        private static bool TryExpandNeighbor(ref SolverContext ctx, Vector2Int current, Vector2Int next, int nextExpected)
        {
            if (!IsAdjacent(current, next) || !ctx.Level.InBounds(next) || IsVisited(ref ctx, next) || next == ctx.EndPos) return false;

            int num = ctx.Level.GetNumber(next);
            if (num > 0 && num != nextExpected) return false;

            int flatIdx = next.y * ctx.Cols + next.x;
            ctx.Visited[flatIdx] = true;
            ctx.Path.Add(next);

            if (Search(ref ctx, num > 0 ? nextExpected + 1 : nextExpected)) return true;

            ctx.Path.RemoveAt(ctx.Path.Count - 1);
            ctx.Visited[flatIdx] = false;
            return false;
        }

        private static bool CheckTopologyAndFindForced(
            ref SolverContext ctx,
            Vector2Int current,
            int visitedCount,
            out Vector2Int forcedCell,
            out bool hasForced)
        {
            forcedCell = default;
            hasForced = false;
            int endFlat = ctx.EndPos.y * ctx.Cols + ctx.EndPos.x;
            int endNeighbors = 0;

            for (int y = 0; y < ctx.Rows; y++)
            {
                for (int x = 0; x < ctx.Cols; x++)
                {
                    int flat = y * ctx.Cols + x;
                    if (ctx.Visited[flat]) continue;

                    Vector2Int cell = new Vector2Int(x, y);
                    if (cell == ctx.EndPos)
                    {
                        endNeighbors = CountOpenNonEndNeighbors(ref ctx, cell);
                        continue;
                    }

                    int open = CountOpenNeighbors(ref ctx, cell);
                    if (IsAdjacent(current, cell))
                    {
                        if (open == 0) return false;
                        if (open == 1)
                        {
                            if (hasForced) return false;
                            forcedCell = cell;
                            hasForced = true;
                        }
                    }
                    else if (open < 2)
                    {
                        return false;
                    }
                }
            }

            if (endNeighbors == 0) return false;

            ctx.BfsToken++;
            int token = ctx.BfsToken;
            int head = 0;
            int tail = 0;

            for (int d = 0; d < 4; d++)
            {
                Vector2Int n = current + Directions[d];
                if (!ctx.Level.InBounds(n)) continue;
                int nFlat = n.y * ctx.Cols + n.x;
                if (ctx.Visited[nFlat] || nFlat == endFlat) continue;

                if (ctx.BfsSeen[nFlat] != token)
                {
                    ctx.BfsSeen[nFlat] = token;
                    ctx.BfsQueue[tail++] = nFlat;
                }
            }

            while (head < tail)
            {
                int curFlat = ctx.BfsQueue[head++];
                int cx = curFlat % ctx.Cols;
                int cy = curFlat / ctx.Cols;

                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + Directions[d].x;
                    int ny = cy + Directions[d].y;
                    if (nx < 0 || nx >= ctx.Cols || ny < 0 || ny >= ctx.Rows) continue;

                    int nFlat = ny * ctx.Cols + nx;
                    if (ctx.Visited[nFlat] || nFlat == endFlat || ctx.BfsSeen[nFlat] == token) continue;

                    ctx.BfsSeen[nFlat] = token;
                    ctx.BfsQueue[tail++] = nFlat;
                }
            }

            return tail == ctx.TotalCells - visitedCount - 1;
        }

        private static int CountOpenNeighbors(ref SolverContext ctx, Vector2Int cell)
        {
            int count = 0;
            for (int d = 0; d < 4; d++)
            {
                int nx = cell.x + Directions[d].x;
                int ny = cell.y + Directions[d].y;
                if (nx >= 0 && nx < ctx.Cols && ny >= 0 && ny < ctx.Rows && !ctx.Visited[ny * ctx.Cols + nx]) count++;
            }
            return count;
        }

        private static int CountOpenNonEndNeighbors(ref SolverContext ctx, Vector2Int cell)
        {
            int count = 0;
            for (int d = 0; d < 4; d++)
            {
                int nx = cell.x + Directions[d].x;
                int ny = cell.y + Directions[d].y;
                if (nx >= 0 && nx < ctx.Cols && ny >= 0 && ny < ctx.Rows &&
                    (nx != ctx.EndPos.x || ny != ctx.EndPos.y) && !ctx.Visited[ny * ctx.Cols + nx])
                {
                    count++;
                }
            }
            return count;
        }

        private static bool IsVisited(ref SolverContext ctx, Vector2Int cell) => ctx.Visited[cell.y * ctx.Cols + cell.x];
        private static bool IsAdjacent(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) == 1;
    }
}
