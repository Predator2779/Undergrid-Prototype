using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Переключает только физический контур обычного тела. Сетка и поверхность для посадки остаются исходными.</summary>
    internal sealed partial class AsteroidGeometry
    {
        private const int MinOutlinePoints = 24;
        private const float ErrorInPitches = 0.4f;
        private Vector2[] _reduced;
        private bool _checkedOutline;
        internal bool Reduced { get; private set; }

        internal int ShapeCount
        {
            get
            {
                int result = _collider && _collider.enabled ? _collider.shapeCount : 0;
                foreach (var collider in _physics.Values)
                    if (collider && collider.enabled) result += collider.shapeCount;
                return result;
            }
        }

        // Убираем зубцы ряда гексов. Допуск меньше половины ширины одной клетки.
        internal static Vector2[] ReduceOutline(Vector2[] source, float pitch)
        {
            if (source.Length < MinOutlinePoints || pitch <= 0) return null;
            var closed = new List<Vector2>(source.Length + 1);
            closed.AddRange(source);
            closed.Add(source[0]);
            var result = new List<Vector2>();
            LineUtility.Simplify(closed, pitch * ErrorInPitches, result);
            if (result.Count < 4 || result[0] != result[^1]) return null;
            result.RemoveAt(result.Count - 1);
            if (result.Count * 4 > source.Length * 3) return null;
            return result.ToArray();
        }

        internal void SetContourDetail(Asteroid rock, bool exact)
        {
            if (IsSectioned || !_collider || _contours.Count != 1 || rock.Layout.Extent != 0) return;
            if (!exact && !Reduced)
            {
                if (!_checkedOutline)
                {
                    _reduced = ReduceOutline(_contours[0].Points, rock.CellScale);
                    _checkedOutline = true;
                }
                if (_reduced == null || rock.Body.IsTouchingLayers()) return;
                _collider.SetPath(0, _reduced);
                Reduced = true;
            }
            else if (exact && Reduced)
            {
                _collider.SetPath(0, _contours[0].Points);
                Reduced = false;
            }
        }
    }
}
