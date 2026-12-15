using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent]
[RequireComponent(typeof(Tilemap))]
public sealed class TimeShiftTilemap : MonoBehaviour
{
    [System.Serializable]
    private struct TilePair
    {
        public Tile PresentTile;
        public Sprite PastSprite;
    }

    [SerializeField] private TilePair[] tiles;

    private Tilemap target;
    private Tile[] pastTiles;
    private TimeShiftController timeShift;
    private TimeFlag appliedFlag = TimeFlag.Present;

    private void OnEnable()
    {
        timeShift = FindFirstObjectByType<TimeShiftController>(FindObjectsInactive.Include);
        if (timeShift == null)
        {
            return;
        }

        timeShift.WorldChanged += Apply;
        Apply(timeShift.CurrentFlag);
    }

    private void OnDisable()
    {
        if (timeShift != null)
        {
            timeShift.WorldChanged -= Apply;
            timeShift = null;
        }
    }

    public void Apply(TimeFlag flag)
    {
        if (appliedFlag == flag || tiles == null || tiles.Length == 0)
        {
            return;
        }

        if (pastTiles == null)
        {
            target = GetComponent<Tilemap>();
            pastTiles = new Tile[tiles.Length];
            for (int index = 0; index < tiles.Length; index++)
            {
                TilePair pair = tiles[index];
                if (pair.PresentTile != null && pair.PastSprite != null)
                {
                    Tile pastTile = Instantiate(pair.PresentTile);
                    pastTile.sprite = pair.PastSprite;
                    pastTiles[index] = pastTile;
                }
            }
        }

        var replacements = new Dictionary<TileBase, Tile>(tiles.Length);
        for (int index = 0; index < tiles.Length; index++)
        {
            Tile pastTile = pastTiles[index];
            if (pastTile != null)
            {
                Tile presentTile = tiles[index].PresentTile;
                if (flag == TimeFlag.Past)
                {
                    replacements.TryAdd(presentTile, pastTile);
                }
                else
                {
                    replacements.Add(pastTile, presentTile);
                }
            }
        }

        var changes = new List<TileChangeData>();
        var cellSettings = new List<(TileFlags Flags, Tile.ColliderType Collider)>();
        foreach (Vector3Int position in target.cellBounds.allPositionsWithin)
        {
            TileBase tile = target.GetTile(position);
            if (tile == null || !replacements.TryGetValue(tile, out Tile replacement))
            {
                continue;
            }

            changes.Add(new TileChangeData(position, replacement, target.GetColor(position), target.GetTransformMatrix(position)));
            cellSettings.Add((target.GetTileFlags(position), target.GetColliderType(position)));
        }

        // 타일을 교체하면 셀별 플래그와 콜라이더 타입이 타일 에셋의 기본값으로 초기화된다.
        target.SetTiles(changes.ToArray(), true);
        for (int index = 0; index < changes.Count; index++)
        {
            Vector3Int position = changes[index].position;
            var settings = cellSettings[index];
            if (target.GetTileFlags(position) != settings.Flags)
            {
                target.SetTileFlags(position, settings.Flags);
            }

            if (target.GetColliderType(position) != settings.Collider)
            {
                target.SetColliderType(position, settings.Collider);
            }
        }

        appliedFlag = flag;
    }

    private void OnDestroy()
    {
        if (pastTiles == null)
        {
            return;
        }

        if (target != null)
        {
            Apply(TimeFlag.Present);
        }

        foreach (Tile tile in pastTiles)
        {
            Destroy(tile);
        }
    }
}
