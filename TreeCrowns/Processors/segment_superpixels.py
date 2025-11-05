import argparse, numpy as np, rasterio, json
from rasterio.windows import Window
from rasterio.features import shapes
from rasterio.enums import Resampling
from skimage.segmentation import slic
from skimage import graph
from scipy.ndimage import generic_filter
from shapely.geometry import shape, mapping
from shapely.ops import unary_union
import fiona

def read_band(path):
    with rasterio.open(path) as ds:
        arr = ds.read(1, masked=True).filled(np.nan).astype("float32")
        prof = ds.profile
    return arr, prof

def nan_to_num01(a):
    a = a.copy()
    m = np.isfinite(a)
    if not m.any(): return np.zeros_like(a)
    amin, amax = a[m].min(), a[m].max()
    if amax == amin: return np.zeros_like(a)
    out = (a - amin) / (amax - amin)
    out[~m] = 0.0
    return out

def local_std(a, size=3):
    def f(window):
        w = window[np.isfinite(window)]
        if w.size == 0: return 0.0
        return np.std(w)
    return generic_filter(a, f, size=size, mode="nearest")

def polygonize(labels, transform, crs_wkt, ndsm, min_area_m2):
    results = []
    for geom, val in shapes(labels.astype(np.int32), mask=labels>0, transform=transform):
        if val == 0: continue
        poly = shape(geom).buffer(0)
        # area in m^2 (pixel area * poly area in pixel units)
        px_area = abs(transform.a) * abs(transform.e)
        area_m2 = poly.area * px_area
        if area_m2 < min_area_m2: continue
        # summary stats from ndsm inside polygon (approx via mask after rasterize if needed)
        results.append((poly, area_m2))
    schema = {"geometry": "Polygon", "properties": {"area_m2":"float"}}
    return results, schema

def write_geojson(polys, schema, crs_wkt, out_path):
    with fiona.open(out_path, "w", driver="GeoJSON", schema=schema, crs_wkt=crs_wkt) as dst:
        for geom, area in polys:
            dst.write({"geometry": mapping(geom), "properties": {"area_m2": float(area)}})

def _weight_mean_color(G, src, dst, n):
    """
    Recompute edge weight (distance between mean 'color' vectors of dst and neighbor n)
    after a merge. Returns a dict with a 'weight' key, as expected by skimage.
    """
    diff = G.nodes[dst]['mean color'] - G.nodes[n]['mean color']
    return {'weight': float((diff ** 2).sum() ** 0.5)}

def merge_mean_color(G, src, dst):
    """
    Before merging src -> dst, update dst's accumulated stats and mean 'color'.
    """
    G.nodes[dst]['total color'] += G.nodes[src]['total color']
    G.nodes[dst]['pixel count'] += G.nodes[src]['pixel count']
    G.nodes[dst]['mean color'] = (
        G.nodes[dst]['total color'] / G.nodes[dst]['pixel count']
    )

def main(a):
    ndsm, prof = read_band(a.ndsm)
    cnt,  _    = read_band(a.count)
    #new line adding slope
    slp,  _    = read_band(a.slope)

    # Feature stack (all normalized to [0,1])
    h  = nan_to_num01(ndsm)
    d  = nan_to_num01(cnt)
    t  = nan_to_num01(local_std(ndsm, size=3))  # simple texture
    s  = nan_to_num01(slp)  # slope normalized

    # Build a 3-band "image" for SLIC: (height, density, texture)
    #img = np.dstack([h, d, t]).astype("float32")

    # 3band stack make height dominant
    img = np.dstack([1.5*h, 0.25*d, 1.0*s]).astype("float32")

    # Initial SLIC superpixels
    labels = slic(
        img, n_segments=a.segments, compactness=a.compactness,
        sigma=a.sigma, start_label=1, channel_axis=2
    )

        # ---- NEW: write raw SLIC polygons to GeoJSON ----
    out_slic = a.out_slic
    if not out_slic:
        # default: <out basename>_slic.geojson
        if a.out.lower().endswith(".geojson"):
            out_slic = a.out[:-8] + "_slic.geojson"
        else:
            out_slic = a.out + "_slic.geojson"

    slic_polys, slic_schema = polygonize(labels, prof["transform"], prof["crs"].to_wkt(), ndsm, a.min_area_m2)
    write_geojson(slic_polys, slic_schema, prof["crs"].to_wkt(), out_slic)
    # -----------------------------------------------

    # Region Adjacency Graph on mean colors (our 3 features)
    rag = graph.rag_mean_color(img, labels, mode="distance")


    labels2 = graph.merge_hierarchical(
        labels, rag,
        thresh=a.merge_threshold,     # e.g., 0.05–0.20 for [0,1]-scaled features
        rag_copy=False,
        in_place_merge=True,
        merge_func=merge_mean_color,  # <- built-in updater for region stats
        weight_func=_weight_mean_color # <- built-in edge weight function
    )

    # Polygonize merged labels
    polys, schema = polygonize(labels2, prof["transform"], prof["crs"].to_wkt(), ndsm, a.min_area_m2)
    write_geojson(polys, schema, prof["crs"].to_wkt(), a.out)

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--ndsm", required=True)
    p.add_argument("--count", required=True)
    p.add_argument("--slope", required=True)      # <-- NEW slope input
    p.add_argument("--out", required=True)
    p.add_argument("--out_slic", default=None)
    p.add_argument("--segments", type=int, default=8000)
    p.add_argument("--compactness", type=float, default=10.0)
    p.add_argument("--sigma", type=float, default=1.0)
    p.add_argument("--merge_threshold", type=float, default=0.08)
    p.add_argument("--weight_height", type=float, default=0.7)
    p.add_argument("--weight_density", type=float, default=0.3)
    p.add_argument("--min_area_m2", type=float, default=4.0)
    args = p.parse_args()
    main(args)