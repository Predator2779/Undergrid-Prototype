using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Строит ближний астероид и хранит оставшиеся доступные для добычи клетки.</summary>
    public sealed class OreField : MonoBehaviour
    {
        [SerializeField] private Hex _prefab;
        [SerializeField] private ElementDefinition _rock;
        [SerializeField] private ElementDefinition _ore;
        [SerializeField, Range(3, 10), Tooltip("Радиус ближнего астероида в клетках")]
        private int _radius = 5;

        private readonly Dictionary<Hex, ElementDefinition> _cells = new();
        private const float RowHeight = 0.75f;
        private const float ColumnWidth = 0.8660254f;

        public int RemainingOre { get; private set; }

        private void Awake()
        {
            foreach (var coord in HexUtils.GenerateHexagon(_radius))
            {
                // На обращённом к станции краю виден выход жилы.
                bool vein = coord.r == 0 || (coord.q == 0 && coord.r > 0) ||
                            (coord.r == -2 && coord.q > 0);
                ElementDefinition material = vein ? _ore : _rock;
                if (vein) RemainingOre++;
                Hex cell = Instantiate(_prefab, transform);
                cell.gameObject.layer = gameObject.layer;
                cell.transform.localScale *= 0.96f;
                cell.transform.localPosition = new Vector3(
                    ColumnWidth * (coord.q + coord.r * 0.5f), RowHeight * coord.r);
                cell.SetHex(new HexData(material));
                _cells.Add(cell, material);
                Paint(cell, 0);
            }
        }

        /// <summary>Возвращает первую клетку на луче, чтобы бурение не проходило сквозь стену.</summary>
        public Hex Locate(Vector2 origin, Vector2 aim, float reach)
        {
            Vector2 direction = aim - origin;
            RaycastHit2D hit = Physics2D.Raycast(origin, direction, reach, 1 << gameObject.layer);
            if (!hit.collider || !hit.collider.TryGetComponent(out Hex cell)) return null;
            return _cells.ContainsKey(cell) ? cell : null;
        }

        /// <summary>Возвращает настройки породы для активной клетки.</summary>
        public ElementDefinition MaterialAt(Hex cell) => _cells[cell];

        /// <summary>Подсвечивает цель по мере добычи и восстанавливает цвет при отмене.</summary>
        public void Paint(Hex cell, float progress)
        {
            if (!cell || !_cells.TryGetValue(cell, out var material)) return;
            Color tint = material == _ore ? new Color(1f, 0.56f, 0.19f) : new Color(0.31f, 0.38f, 0.51f);
            float shade = 0.82f + 0.18f * Mathf.PerlinNoise(cell.transform.localPosition.x * 2,
                cell.transform.localPosition.y * 2);
            tint = Color.Lerp(Color.black, tint, shade);
            cell.SetColor(Color.Lerp(tint, Color.white, progress));
        }

        /// <summary>Удаляет гекс только после успешной передачи его содержимого в ранец.</summary>
        public bool TryExtract(Hex cell, Sortie sortie)
        {
            if (!cell || !_cells.TryGetValue(cell, out var material)) return false;
            if (!sortie.TryMine(material.Value, material.EnergyCost)) return false;

            if (material == _ore) RemainingOre--;
            _cells.Remove(cell);
            cell.gameObject.SetActive(false);
            Destroy(cell.gameObject);
            return true;
        }
    }
}
