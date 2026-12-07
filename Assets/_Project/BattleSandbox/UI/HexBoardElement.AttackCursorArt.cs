using UnityEngine;
using UnityEngine.UIElements;

namespace KingdomSurvival.BattleSandbox
{
    // Рисованные значки атаки (бриф ATTACK_CURSOR_ICONS_ART_BRIEF_RU.md, 07.12.2026):
    // меч — ближний удар, поворачивается остриём к цели; стрела — выстрел.
    // Картинки лежат в Resources/AttackCursor (растр не в Git). Без картинки
    // остаётся прежний значок, нарисованный кодом (DrawAttackCursor).
    public sealed partial class HexBoardElement
    {
        internal const string AttackCursorSwordPath = "AttackCursor/AttackCursor_Sword";
        internal const string AttackCursorArrowPath = "AttackCursor/AttackCursor_Arrow";
        // Сторона квадратного значка на поле, px (предмет занимает ~80% ширины).
        private const float AttackCursorArtSize = 46f;

        private static Texture2D attackCursorSword;
        private static Texture2D attackCursorArrow;
        private static bool attackCursorArtLoaded;
        private Image attackCursorImage;

        private static Texture2D GetAttackCursorArt(bool ranged)
        {
            if (!attackCursorArtLoaded)
            {
                attackCursorArtLoaded = true;
                attackCursorSword = Resources.Load<Texture2D>(AttackCursorSwordPath);
                attackCursorArrow = Resources.Load<Texture2D>(AttackCursorArrowPath);
            }
            return ranged ? attackCursorArrow : attackCursorSword;
        }

        // Есть ли рисунок для текущего значка (тогда кодовый значок не рисуется).
        private bool HasAttackCursorArt => GetAttackCursorArt(hoverRangedAttack) != null;

        private void SyncAttackCursorArt()
        {
            Texture2D art = attackCursorActive && !IsAnimating && battle != null
                ? GetAttackCursorArt(hoverRangedAttack)
                : null;
            if (art == null)
            {
                if (attackCursorImage != null)
                    attackCursorImage.style.display = DisplayStyle.None;
                return;
            }

            if (attackCursorImage == null)
            {
                attackCursorImage = new Image
                {
                    name = "sandbox-attack-cursor-art",
                    pickingMode = PickingMode.Ignore,
                    scaleMode = ScaleMode.ScaleToFit
                };
                attackCursorImage.style.position = Position.Absolute;
                attackCursorImage.style.width = AttackCursorArtSize;
                attackCursorImage.style.height = AttackCursorArtSize;
                attackCursorOverlay.Add(attackCursorImage);
            }

            attackCursorImage.image = art;
            attackCursorImage.style.left = hoverCursorPosition.x - AttackCursorArtSize * 0.5f;
            attackCursorImage.style.top = hoverCursorPosition.y - AttackCursorArtSize * 0.5f;
            // Рисунок смотрит вправо; меч поворачивается по направлению удара
            // (ось Y интерфейса вниз — положительный угол по часовой стрелке).
            Vector2 direction = hoverRangedAttack || hoverAttackDirection.sqrMagnitude <= 0.001f
                ? Vector2.right
                : hoverAttackDirection.normalized;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            attackCursorImage.style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
            attackCursorImage.style.display = DisplayStyle.Flex;
        }
    }
}
