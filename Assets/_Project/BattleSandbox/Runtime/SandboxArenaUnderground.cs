using System;
using System.Collections.Generic;
using System.Linq;

namespace KingdomSurvival.BattleSandbox
{
    // 01.12.2026 (решения пользователя по брифу LOCATION_BATTLE_ARENAS_ART_BRIEF_RU):
    // форма подземного поля. Рамка и камера арены прежние (10×7, 58 клеток);
    // проходимая часть вырезается внутри, остальное — толща породы (клетки
    // отключены: их нет в бою, рисунок показывает камень и стены).
    public enum SandboxArenaForm
    {
        // Обычная арена (наземные темы): ничего не вырезается.
        Open,
        // Почти полное поле, неровный край, выступы стены.
        Hall,
        // Коридор шириной 2–3 клетки с изгибом.
        Passage,
        // Два малых зала, соединённые узким местом.
        Throat,
        // Малое поле: отряд прижат к стене.
        Niche,
        // Выбор по seed боя из четырёх форм.
        Random
    }

    public static class SandboxArenaForms
    {
        public static readonly SandboxArenaForm[] Concrete =
        {
            SandboxArenaForm.Hall,
            SandboxArenaForm.Passage,
            SandboxArenaForm.Throat,
            SandboxArenaForm.Niche
        };

        public static string Id(SandboxArenaForm form)
        {
            switch (form)
            {
                case SandboxArenaForm.Hall: return "hall";
                case SandboxArenaForm.Passage: return "passage";
                case SandboxArenaForm.Throat: return "throat";
                case SandboxArenaForm.Niche: return "niche";
                case SandboxArenaForm.Random: return "random";
                default: return "open";
            }
        }

        public static string Label(SandboxArenaForm form)
        {
            switch (form)
            {
                case SandboxArenaForm.Hall: return "Зал";
                case SandboxArenaForm.Passage: return "Узкий ход";
                case SandboxArenaForm.Throat: return "Горловина";
                case SandboxArenaForm.Niche: return "Ниша";
                case SandboxArenaForm.Random: return "Случайно";
                default: return "Открытое поле";
            }
        }

        public static bool TryParse(string id, out SandboxArenaForm form)
        {
            foreach (SandboxArenaForm candidate in Enum.GetValues(typeof(SandboxArenaForm)))
            {
                if (string.Equals(Id(candidate), id, StringComparison.OrdinalIgnoreCase))
                {
                    form = candidate;
                    return true;
                }
            }
            form = SandboxArenaForm.Open;
            return false;
        }

        // Формы с одним путём сближения: второй подход не требуется.
        public static bool IsNarrow(SandboxArenaForm form) =>
            form == SandboxArenaForm.Passage || form == SandboxArenaForm.Throat || form == SandboxArenaForm.Niche;

        // «Случайно» — одна из четырёх форм по seed (тот же seed — та же форма).
        public static SandboxArenaForm Resolve(SandboxArenaForm form, int seed)
        {
            if (form != SandboxArenaForm.Random)
                return form;
            return Concrete[new Random(seed ^ 0x5f3759df).Next(Concrete.Length)];
        }

        // Сколько проходимых клеток нужно сверх числа бойцов (место для хода).
        public const int SpareCells = 4;

        // Клетки рамки, закрытые толщей породы. Форма уже конкретная (не Random).
        // Поле не вмещает бой — берётся следующая, более просторная форма
        // (ниша → горловина → зал); зал вмещает любой бой.
        public static HashSet<HexCoord> Carve(SandboxArenaForm form, int seed, int unitCount)
        {
            HashSet<HexCoord> blocked = new HashSet<HexCoord>();
            if (form == SandboxArenaForm.Open || form == SandboxArenaForm.Random)
                return blocked;
            SandboxArenaForm current = form;
            while (true)
            {
                HashSet<HexCoord> open = Largest(OpenCells(current, seed));
                if (open.Count >= unitCount + SpareCells || current == SandboxArenaForm.Hall)
                {
                    foreach (HexCoord cell in SandboxArenaShape.Cells())
                        if (!open.Contains(cell))
                            blocked.Add(cell);
                    return blocked;
                }
                current = current == SandboxArenaForm.Niche ? SandboxArenaForm.Throat
                    : current == SandboxArenaForm.Throat ? SandboxArenaForm.Hall
                    : SandboxArenaForm.Hall;
            }
        }

        private static HashSet<HexCoord> OpenCells(SandboxArenaForm form, int seed)
        {
            Random rng = new Random(seed * 31 + (int)form * 7919);
            switch (form)
            {
                case SandboxArenaForm.Passage: return Passage(rng);
                case SandboxArenaForm.Throat: return Throat(rng);
                case SandboxArenaForm.Niche: return Niche(rng);
                default: return Hall(rng);
            }
        }

        private static bool IsEdge(HexCoord cell) =>
            cell.R == 0 || cell.R == SandboxArenaShape.Height - 1 ||
            cell.Q == SandboxArenaShape.GetRowStart(cell.R) ||
            cell.Q == SandboxArenaShape.GetRowStart(cell.R) + SandboxArenaShape.GetRowLength(cell.R) - 1;

        // Зал: всё поле, кроме неровного края и 1–2 выступов стены в середине.
        private static HashSet<HexCoord> Hall(Random rng)
        {
            HashSet<HexCoord> open = new HashSet<HexCoord>(SandboxArenaShape.Cells());
            foreach (HexCoord cell in SandboxArenaShape.Cells().ToList())
            {
                // Края у стартов сторон (колонки 0–1 и 8–9) не трогаются.
                bool sideStart = cell.Q <= 1 || cell.Q >= 8;
                if (IsEdge(cell) && !sideStart && rng.NextDouble() < 0.45)
                    open.Remove(cell);
            }
            int bulges = 1 + rng.Next(2);
            for (int i = 0; i < bulges; i++)
            {
                bool top = rng.Next(2) == 0;
                HexCoord anchor = new HexCoord(3 + rng.Next(4), top ? 1 : SandboxArenaShape.Height - 2);
                open.Remove(anchor);
                if (rng.NextDouble() < 0.5)
                    open.Remove(new HexCoord(anchor.Q + (rng.Next(2) == 0 ? -1 : 1), anchor.R));
            }
            return open;
        }

        // Узкий ход: ломаная от левого края к правому через точку изгиба,
        // ширина 2–3 клетки (соседи пути добавляются с одной стороны).
        private static HashSet<HexCoord> Passage(Random rng)
        {
            int r0 = 2 + rng.Next(3), r1 = 2 + rng.Next(3);
            HexCoord start = new HexCoord(SandboxArenaShape.GetRowStart(r0), r0);
            HexCoord end = new HexCoord(SandboxArenaShape.GetRowStart(r1) + SandboxArenaShape.GetRowLength(r1) - 1, r1);
            HexCoord bend = new HexCoord(4 + rng.Next(2), 1 + rng.Next(5));
            List<HexCoord> path = SandboxHexLine.Line(start, bend).Concat(SandboxHexLine.Line(bend, end))
                .Where(SandboxArenaShape.Contains).Distinct().ToList();
            HashSet<HexCoord> open = new HashSet<HexCoord>(path);
            // Сторона расширения меняется изредка — ход то шире, то уже.
            int side = rng.Next(2);
            foreach (HexCoord cell in path)
            {
                if (rng.NextDouble() < 0.15)
                    side = 1 - side;
                HexCoord[] around = cell.Neighbors().Where(SandboxArenaShape.Contains).ToArray();
                HexCoord[] lane = around.Where(n => side == 0 ? n.R < cell.R || (n.R == cell.R && n.Q > cell.Q) : n.R > cell.R || (n.R == cell.R && n.Q < cell.Q)).ToArray();
                if (lane.Length > 0)
                    open.Add(lane[rng.Next(lane.Length)]);
                if (rng.NextDouble() < 0.3 && around.Length > 0)
                    open.Add(around[rng.Next(around.Length)]);
            }
            // Концы хода — стартовые края: по клетке вверх и вниз.
            foreach (HexCoord cell in new[] { start, end })
                foreach (HexCoord n in cell.Neighbors().Where(SandboxArenaShape.Contains))
                    if (Math.Abs(n.R - cell.R) == 1)
                        open.Add(n);
            return open;
        }

        // Горловина: два малых зала (радиус 2, край неровный) и узкое место
        // шириной в клетку между ними.
        private static HashSet<HexCoord> Throat(Random rng)
        {
            HexCoord left = new HexCoord(2, 2 + rng.Next(3));
            HexCoord right = new HexCoord(7, 2 + rng.Next(3));
            HashSet<HexCoord> open = new HashSet<HexCoord>();
            foreach (HexCoord center in new[] { left, right })
                foreach (HexCoord cell in SandboxArenaShape.Cells())
                {
                    int d = cell.DistanceTo(center);
                    if (d <= 1 || (d == 2 && rng.NextDouble() < 0.8))
                        open.Add(cell);
                }
            // Стартовые края сторон.
            foreach (HexCoord cell in SandboxArenaShape.Cells())
                if ((cell.Q <= 1 && left.DistanceTo(cell) <= 3) || (cell.Q >= 8 && right.DistanceTo(cell) <= 3))
                    open.Add(cell);
            HexCoord neckA = new HexCoord(4, 2 + rng.Next(3));
            HexCoord neckB = new HexCoord(5, Math.Max(1, Math.Min(5, neckA.R + rng.Next(3) - 1)));
            foreach (HexCoord cell in SandboxHexLine.Line(left, neckA).Concat(SandboxHexLine.Line(neckA, neckB)).Concat(SandboxHexLine.Line(neckB, right)))
                if (SandboxArenaShape.Contains(cell))
                    open.Add(cell);
            // Узкое место остаётся узким: соседи шейки (колонки 4–5) закрыты.
            foreach (HexCoord cell in open.ToList())
                if ((cell.Q == 4 || cell.Q == 5) && cell != neckA && cell != neckB &&
                    cell.DistanceTo(left) > 2 && cell.DistanceTo(right) > 2)
                    open.Remove(cell);
            return open;
        }

        // Ниша: один малый зал в середине поля и короткий отход к одной стороне.
        private static HashSet<HexCoord> Niche(Random rng)
        {
            HexCoord center = new HexCoord(4 + rng.Next(2), 3);
            HashSet<HexCoord> open = new HashSet<HexCoord>(SandboxArenaShape.Cells().Where(cell => cell.DistanceTo(center) <= 2));
            // Неровный край: несколько клеток внешнего кольца закрыты.
            foreach (HexCoord cell in open.Where(cell => cell.DistanceTo(center) == 2).ToList())
                if (rng.NextDouble() < 0.25)
                    open.Remove(cell);
            // Отход: по клетке-две к обоим краям ряда центра (старты сторон).
            for (int q = SandboxArenaShape.GetRowStart(3); q < SandboxArenaShape.GetRowStart(3) + SandboxArenaShape.GetRowLength(3); q++)
            {
                HexCoord cell = new HexCoord(q, 3);
                if (Math.Abs(q - center.Q) <= 4)
                    open.Add(cell);
            }
            return open;
        }

        // Наибольший связный кусок (клетки, отрезанные от него, — порода).
        private static HashSet<HexCoord> Largest(HashSet<HexCoord> open)
        {
            HashSet<HexCoord> best = new HashSet<HexCoord>();
            HashSet<HexCoord> seen = new HashSet<HexCoord>();
            foreach (HexCoord start in open.OrderBy(c => c))
            {
                if (seen.Contains(start))
                    continue;
                HashSet<HexCoord> part = new HashSet<HexCoord> { start };
                Queue<HexCoord> frontier = new Queue<HexCoord>();
                frontier.Enqueue(start);
                seen.Add(start);
                while (frontier.Count > 0)
                {
                    HexCoord current = frontier.Dequeue();
                    foreach (HexCoord next in current.Neighbors())
                    {
                        if (!open.Contains(next) || seen.Contains(next))
                            continue;
                        seen.Add(next);
                        part.Add(next);
                        frontier.Enqueue(next);
                    }
                }
                if (part.Count > best.Count)
                    best = part;
            }
            return best;
        }
    }

    public static partial class SandboxArenaGenerator
    {
        // Пещера (и нора — её вариант): щебень, натёки (низкое укрытие),
        // колонны (высокая преграда), обвал (завал), в зале — уступ, лужа и
        // провал. Нора: вместо лужи — сырая глина, преград меньше.
        private static void Cave(Builder b, bool lair)
        {
            bool hall = b.Plan.Form == SandboxArenaForm.Hall || b.Plan.Form == SandboxArenaForm.Open;
            if (hall)
                b.Hills(b.Middle(), b.Special(0.25, SandboxArenaPart.Hills));
            foreach (HexCoord cell in b.Blob(b.Middle(), b.Special(0.35), b.Free))
                b.Ground(cell, SandboxGround.Rubble);
            if (lair)
            {
                foreach (HexCoord cell in b.Blob(b.Anywhere(), b.Special(0.30), b.Free))
                    b.Ground(cell, SandboxGround.Mud);
            }
            else if (hall && !b.Simple)
            {
                foreach (HexCoord cell in b.Blob(b.Anywhere(), b.Special(0.15), b.Free))
                    b.Ground(cell, SandboxGround.ShallowWater);
            }
            double scale = lair ? 0.7 : 1.0;
            b.Scatter(SandboxObjectKind.Trunk, (int)Math.Round(b.Obstacles(0.35) * scale), 1);
            b.Scatter(SandboxObjectKind.StoneWall, (int)Math.Round(b.Obstacles(0.45) * scale), 2);
            b.Scatter(SandboxObjectKind.Deadfall, b.Obstacles(0.25), 1);
            if (hall && !b.Simple)
                b.Pit();
        }

        // Шахта: стойки крепи (высокие), кучи руды (низкое укрытие), рухнувшая
        // крепь (завал), отвал породы (щебень), в зале — шурф под воротом.
        private static void Mine(Builder b)
        {
            bool hall = b.Plan.Form == SandboxArenaForm.Hall || b.Plan.Form == SandboxArenaForm.Open;
            foreach (HexCoord cell in b.Blob(b.Middle(), b.Special(0.40), b.Free))
                b.Ground(cell, SandboxGround.Rubble);
            b.Scatter(SandboxObjectKind.Trunk, b.Obstacles(0.5), 1);
            b.Scatter(SandboxObjectKind.StoneWall, b.Obstacles(0.4), 2);
            b.Scatter(SandboxObjectKind.Deadfall, b.Obstacles(0.3), 1);
            if (hall && !b.Simple)
                b.Pit();
        }

        // Погреб руин: нижние венцы сгоревшего сруба (низкое укрытие), остов
        // печи (высокая преграда, одна), рухнувшая кровля (завал), зола и щепа.
        private static void RuinCellar(Builder b)
        {
            foreach (HexCoord cell in b.Blob(b.Middle(), b.Special(0.35), b.Free))
                b.Ground(cell, SandboxGround.Rubble);
            b.Scatter(SandboxObjectKind.StoneWall, b.Obstacles(0.6), 2);
            b.Scatter(SandboxObjectKind.Trunk, Math.Min(1, Math.Max(b.Simple ? 0 : 1, b.Obstacles(0.2))), 1);
            b.Scatter(SandboxObjectKind.Deadfall, b.Obstacles(0.35), 1);
        }

        private sealed partial class Builder
        {
            // Провал (или шурф): одна клетка обрыва в средней части поля.
            public void Pit()
            {
                List<HexCoord> options = SandboxArenaShape.Cells().Where(c => c.Q >= 3 && c.Q <= 6 && CanBlock(c)).ToList();
                if (options.Count > 0)
                    Ground(options[Rng.Next(options.Count)], SandboxGround.Cliff);
            }
        }
    }
}
