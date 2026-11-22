using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The two city atlases (Assets/Resources/World, drawn by Tools/world/gen_atlas.py) and their cells. A cell is a
    /// tileable module; `Width`/`Height` are its size in metres, so a wall's UVs are (metres along / Width,
    /// metres up / Height) plus the cell index in UV.z. NGCity.shader tiles inside the cell.
    /// </summary>
    public static class CityAtlas
    {
        public readonly struct CellInfo
        {
            public readonly int Index;
            public readonly float Width, Height;
            public CellInfo(int index, float w, float h) { Index = index; Width = w; Height = h; }
        }

        // Facade atlas.
        public static readonly CellInfo Clapboard = new CellInfo(0, 2.4f, 3.4f);
        public static readonly CellInfo ClapboardPlain = new CellInfo(1, 2.4f, 3.4f);
        public static readonly CellInfo Stucco = new CellInfo(2, 3.6f, 3.2f);
        public static readonly CellInfo StuccoArched = new CellInfo(3, 3.6f, 3.4f);
        public static readonly CellInfo StuccoPlain = new CellInfo(4, 3.6f, 3.2f);
        public static readonly CellInfo Arcade = new CellInfo(5, 3.2f, 3.4f);
        public static readonly CellInfo Curtain = new CellInfo(6, 1.5f, 3.8f);
        public static readonly CellInfo Deco = new CellInfo(7, 2.0f, 3.6f);
        public static readonly CellInfo Brick = new CellInfo(8, 3.0f, 3.8f);
        public static readonly CellInfo Concrete = new CellInfo(9, 3.0f, 3.2f);
        public static readonly CellInfo Shopfront = new CellInfo(10, 5.0f, 4.5f);
        public static readonly CellInfo Garage = new CellInfo(11, 6.0f, 3.0f);
        public static readonly CellInfo Motel = new CellInfo(12, 4.0f, 3.0f);
        public static readonly CellInfo Corrugated = new CellInfo(13, 4.0f, 4.0f);
        public static readonly CellInfo Rollup = new CellInfo(14, 4.0f, 4.0f);
        public static readonly CellInfo Board = new CellInfo(15, 3.0f, 3.0f);

        // Ground and roof atlas.
        public static readonly CellInfo Asphalt = new CellInfo(0, 6f, 6f);
        public static readonly CellInfo AsphaltPatched = new CellInfo(1, 8f, 8f);
        public static readonly CellInfo Sidewalk = new CellInfo(2, 3f, 3f);
        public static readonly CellInfo Pavers = new CellInfo(3, 3f, 3f);
        public static readonly CellInfo Sand = new CellInfo(4, 6f, 6f);
        public static readonly CellInfo DryGrass = new CellInfo(5, 4f, 4f);
        public static readonly CellInfo Lawn = new CellInfo(6, 4f, 4f);
        public static readonly CellInfo IcePlant = new CellInfo(7, 3f, 3f);
        public static readonly CellInfo Planks = new CellInfo(8, 3f, 3f);
        public static readonly CellInfo Quay = new CellInfo(9, 8f, 8f);
        public static readonly CellInfo RoofMembrane = new CellInfo(10, 6f, 6f);
        public static readonly CellInfo Clay = new CellInfo(11, 2f, 2f);
        public static readonly CellInfo Shingle = new CellInfo(12, 2f, 2f);
        public static readonly CellInfo LotAsphalt = new CellInfo(13, 6f, 6f);
        public static readonly CellInfo Mulch = new CellInfo(14, 3f, 3f);
        public static readonly CellInfo Block = new CellInfo(15, 4f, 4f);

        static Material facade, ground, terrain, water;

        static Texture2D Load(string name)
        {
            var t = Resources.Load<Texture2D>("World/" + name);
            if (t == null)
            {
                Debug.LogWarning("[NG World] missing atlas " + name);
                return Texture2D.grayTexture;
            }
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.wrapMode = TextureWrapMode.Repeat;
            return t;
        }

        static Material Make(string key, Texture2D albedo, Texture2D detail, float tintAll, float interior, float wet)
        {
            var m = Mats.City(key);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_DetailMap", detail);
            m.SetFloat("_TintAll", tintAll);
            m.SetFloat("_Interior", interior);
            m.SetFloat("_WetAffects", wet);
            m.SetFloat("_Smooth", 1f);
            m.SetFloat("_Cells", 4f);
            return m;
        }

        /// <summary>Every wall: one material for all facade styles.</summary>
        public static Material Facade => facade != null ? facade : facade = Make("city.facade", Load("facade_albedo"), Load("facade_detail"), 0, 1, 0);

        /// <summary>Streets, sidewalks, sand, grass, roofs.</summary>
        public static Material Ground => ground != null ? ground : ground = Make("city.ground", Load("ground_albedo"), Load("ground_detail"), 0, 0, 1);

        /// <summary>The hills: the ground atlas with the vertex colour over everything (golden grass, oak shade).</summary>
        public static Material Terrain => terrain != null ? terrain : terrain = Make("city.terrain", Load("ground_albedo"), Load("ground_detail"), 1, 0, 0);

        public static Material Water
        {
            get
            {
                if (water != null) return water;
                water = Mats.WaterMat("city.water");
                if (water.HasProperty("_NormalTex")) { water.SetTexture("_NormalTex", Textures.WaterNormal()); water.SetFloat("_Ripple", 0.45f); }
                return water;
            }
        }

        /// <summary>UV for a point on a wall: metres along the wall and up, scaled to the cell.</summary>
        public static Vector3 Uv(CellInfo c, float along, float up) => new Vector3(along / c.Width, up / c.Height, c.Index);
    }
}
