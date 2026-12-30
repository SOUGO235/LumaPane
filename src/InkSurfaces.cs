namespace LumaPane
{
    internal sealed partial class LightPainter
    {
        // These passes exchange two RGBA8 surfaces, each one texel per
        // 8x8 client pixels. They only run when rebuilding the stroke map.
        // Every decision is spatial, so a scroll cannot inherit an old mask.
        private const string SurfaceShader = InkInputs + @"
// Stagger 16 raw samples across each tile. Bilinear averages alone
// make a line of small antialiased text look like a textured photo.
// Output the luminance extremes and how much of the tile each occupies.
float4 InkMaterials(Interpolated input) : SV_Target {
    float2 uv = bounds.xy + input.position.xy * delta.xy * 16;
    float low = 1, high = 0;
    float4 samples[4];
    [unroll] for (int i=0; i<4; ++i)
    [unroll] for (int j=0; j<4; ++j) {
        float2 offset = float2(4*j-7+2*(i%2), 4*i-7+2*(j%2));
        float level = gray(inkSample(uv+offset*delta.xy).rgb);
        samples[i][j] = level;
        low = min(low,level);
        high = max(high,level);
    }
    float2 weight = 0;
    [unroll] for (int k=0; k<4; ++k)
        weight += float2(dot(step(samples[k]-low,0.009),1.0), dot(step(high-samples[k],0.009),1.0));
    return float4(low,high,weight/16);
}

float4 tileAt(float2 p) { return blocks.SampleLevel(linearClamp,p,0); }

// Look for repeated panel colours. XY requires an almost exact match,
// ZW tolerates small shade changes between panes in the same theme.
float4 matchTile(float2 level, float4 other) {
    float2 dist = min(abs(level-other.x)+0.48*saturate(0.35-other.z),
                      abs(level-other.y)+0.48*saturate(0.35-other.w));
    return 1.0-smoothstep(float4(0.0039,0.0039,0.06,0.06),float4(0.0117,0.0117,0.14,0.14),dist.xyxy);
}

float4 panelMatch(float2 level, float2 at) { return matchTile(level,tileAt(at)); }

float4 InkSurfaces(Interpolated input) : SV_Target {
    float2 p = input.uv, r = tuning.yz*2;
    float4 home = tileAt(p);
    float4 west = 0, north = 0, south = 0, east = 0;
    [unroll] for (int k=0; k<4; ++k) {
        float radius = 25+k*k*15;
        float2 x = float2(radius,0)*r, y = float2(0,radius)*r;
        float2 tilt = float2(0.42,0.3)*((k%2==0) ? -1 : 1);
        float2 v = x+y*tilt.x, w = y-x*tilt.y;
        west  += panelMatch(home.xy,p-x)+panelMatch(home.xy,p-v);
        east  += panelMatch(home.xy,p+x)+panelMatch(home.xy,p+v);
        north += panelMatch(home.xy,p-y)+panelMatch(home.xy,p-w);
        south += panelMatch(home.xy,p+y)+panelMatch(home.xy,p+w);
    }
    float4 count = west+north+south+east;
    float4 strongest = max(max(west,north),max(south,east));
    float4 same = max(smoothstep(float4(10,10,7,7),float4(15,15,11,11),count),
                      smoothstep(float4(5,5,4,4),float4(7,7,6,6),strongest));
    // A raised card or composer is usually a few shades lighter than a
    // dark page or darker than a light page. Require both a consistent
    // nearby fill and a small shift towards mid-grey at a window edge.
    // A matching tone in the picture alone is not enough.
    float4 side = 0;
    float2 raised = 0, shade = min(home.xy,1.0-home.xy);
    float2 edgeUV[4] = {float2(p.x,0.01),float2(p.x,0.99),float2(0.01,p.y),float2(0.99,p.y)};
    [unroll] for (int edge=0; edge<4; ++edge) {
        float4 other = tileAt(edgeUV[edge]);
        side += matchTile(home.xy,other);
        float2 lift = shade-min(other.x,1.0-other.x);
        raised += smoothstep(0.006,0.025,lift) * (1.0-smoothstep(0.11,0.19,abs(home.xy-other.x)))
                * smoothstep(0.24,0.45,other.z);
    }
    // A narrow composer may have a gentle gradient and just one
    // attachment. Follow the tint in either direction for three samples
    // 96 pixels apart. A thumbnail alone cannot establish the strip.
    float2 band = 0;
    [branch] if (any(raised>0.62)) {
        [unroll] for (int d=-1; d<=1; d+=2) {
            float2 along = 0;
            [unroll] for (int i=1; i<=3; ++i) {
                float4 nextTile = tileAt(p+float2(d*i*12,0)*r);
                float2 dist = min(abs(nextTile.x-home.xy)+0.2*saturate(0.28-nextTile.z),
                                  abs(nextTile.y-home.xy)+0.2*saturate(0.28-nextTile.w));
                along += 1.0-smoothstep(0.012,0.033,dist);
            }
            band = max(band,along);
        }
    }
    float2 panel = smoothstep(0.80,1.92,strongest.xy)*smoothstep(0.17,0.98,raised);
    // A wide toolbar may have its own fill. A slightly different sheet
    // surrounded by the same panel on all sides can be an open screenshot.
    float4 left = panelMatch(home.xy,p-float2(0.38,0))+panelMatch(home.xy,p-float2(0.55,0));
    float4 right = panelMatch(home.xy,p+float2(0.38,0))+panelMatch(home.xy,p+float2(0.55,0));
    float2 ribbon = (1.0-smoothstep(2.80,3.9,side.zw))*smoothstep(1.10,1.60,max(left.xy,right.xy));
    float2 strip = smoothstep(2.01,2.87,band)*smoothstep(0.62,1.93,raised);
    panel = max(panel,strip);
    same.zw = max(same.zw,strip);
    same.xy = max(same.xy,same.zw*max(panel,ribbon));
    // Dense glyphs may leave only a few samples of known paper in a tile.
    // Strengthen the loose vote without bridging a screenshot's interior.
    float2 support = max(smoothstep(0.35,1.20,side.xy),panel);
    float2 fill = home.zw+saturate(0.75-home.zw)*smoothstep(0.04,0.18,home.zw)*support;
    float4 weight = float4(lerp(home.zw,fill,panel),fill)*saturate(same+side);
    // Loose and strict panel scores, probable panel shade and opposite shade.
    return float4(max(weight.z,weight.w),max(weight.x,weight.y),weight.z>=weight.w ? home.xy : home.yx);
}

float vivid(float2 uv) {
    float3 c = inkSample(uv).rgb;
    return smoothstep(0.20,0.38,max(c.r,max(c.g,c.b))-min(c.r,min(c.g,c.b)));
}

// Find graphic interiors at two scales. Repeated low-contrast cells and
// colour accents need local relief even when they have no large interior.
float4 InkBridge(Interpolated input) : SV_Target {
    float2 p = input.uv, r = tuning.yz*2;
    float near = 0, wide = 0, low = 1, high = 0, empty = 0, nearest = 0;
    float reference = 0, precise = 0;
    [unroll] for (int j=-1; j<=1; ++j)
    [unroll] for (int i=-1; i<=1; ++i) {
        float4 b = tileAt(p+r*float2(i,j));
        near += b.x/9;
        precise += b.y/9;
        if (b.x>nearest) { nearest = b.x; reference = b.z; }
        empty += 1.0-smoothstep(0.065,0.24,b.x);
        wide += tileAt(p+r*float2(i,j)*2.0).x/9;
        low = min(low,min(b.z,b.w));
        high = max(high,max(b.z,b.w));
    }
    float range = high-low;
    float mark = (1.0-smoothstep(0.28,0.46,near)) * (1.0-smoothstep(0.39,0.62,wide)) * smoothstep(1.8,3.3,empty);
    // A compact button can fit entirely inside the wider ring. Require
    // continuous fill to avoid the extreme contrast of individual letters.
    float compact = (1.0-smoothstep(0.29,0.46,near))*smoothstep(1.85,3.30,empty);
    mark = max(mark,compact*smoothstep(0.45,0.60,range)*(1-smoothstep(0.75,0.9,range)));
    float grid = smoothstep(0.024,0.051,range)*(1.0-smoothstep(0.088,0.105,range));
    // A long, flat step between two panels is not a row of chart cells.
    grid *= 1.0-smoothstep(0.62,0.82,precise);
    float filled = smoothstep(0.16,0.30,1-precise)*smoothstep(0.12,0.26,1-wide);
    grid = max(grid,filled*(1-smoothstep(0.48,0.58,range)));
    [branch] if (precise<0.80 && range<0.80) {
        float2 uv = bounds.xy+input.position.xy*delta.xy*16;
        float2 d = delta.xy*19, f = d*float2(-1,1);
        float2 h = delta.xy*float2(28,0), v = delta.xy*float2(0,28);
        float groups = vivid(uv+d)+vivid(uv-d)+vivid(uv+f)+vivid(uv-f)
                     + vivid(uv-h)+vivid(uv+h)+vivid(uv-v)+vivid(uv+v);
        grid = max(grid,smoothstep(0.61,1.7,groups));
    }
    // Use the paper in the current tile first. At a seam, a more distant
    // tile can belong to the other side of an attachment or input field.
    float4 focal = tileAt(p);
    reference = lerp(reference,focal.z,smoothstep(0.11,0.36,focal.x));
    float base = low+high>1 ? high : low;
    float paper = lerp(reference,base,grid*(1.0-smoothstep(0.12,0.24,range)));
    return float4(mark,1.0-lerp(precise,focal.y,0.50),paper,grid);
}

// Join opposite sides across neutral areas inside a picture. Short
// paths cover a glyph in a filled button. Long paths need evidence
// from several directions to avoid filling gaps between text lines.
float4 InkInterior(Interpolated input) : SV_Target {
    float2 p = input.uv, r = tuning.yz*2;
    float2 x = float2(r.x,0), y = float2(0,r.y);
    float4 home = tileAt(p), rays = 0, shortRays = 0, close = 0;
    float4 route = 1, path = 1, extent = 0;
    float disk = 0, bulk = 0, attached = 0, volume = 0;
    [unroll] for (int n=1; n<=13; ++n) {
        float len = n<=6 ? n : n+(n-6)*(n-5)*0.90;
        float2 a = tileAt(p-x*len).xy, b = tileAt(p+x*len).xy;
        float2 c = tileAt(p-y*len).xy, d = tileAt(p+y*len).xy;
        float4 hits = float4(a.x,b.x,c.x,d.x);
        float4 weight = float4(a.y,b.y,c.y,d.y);
        path = min(path,smoothstep(0.23,0.50,weight));
        extent = max(extent,len*path);
        volume += dot(hits,1.0);
        if (n<=5) {
            route = min(route,smoothstep(0.065,0.132,weight));
            float4 found = route*hits;
            attached = max(attached,max(max(found.x,found.y),max(found.z,found.w)));
        }
        rays = max(hits,rays);
        if (n==2) close = rays;
        if (n==5) shortRays = rays;
        if (n>=6 && n<=11) {
            float2 z = r*len*0.72, v = float2(z.x,-z.y);
            float4 arc = float4(tileAt(p-z).x,tileAt(p+z).x,tileAt(p-v).x,tileAt(p+v).x);
            bulk = max(bulk,dot(arc+hits,1.0));
            volume += dot(arc,1.0);
        }
        disk = max(disk,dot(hits,1));
    }
    float2 across = min(rays.xz,rays.yw);
    float2 reach = max(shortRays.xz,shortRays.yw);
    float band = max(min(across.x,reach.y),min(across.y,reach.x));
    float frame = min(across.x,across.y);
    float mass = smoothstep(3.5,4.9,bulk);
    float inside = max(max(frame*mass,smoothstep(5.5,6.6,bulk)),
                       band*max(smoothstep(1.15,2.0,disk),smoothstep(0.12,0.32,home.y)));
    float active = max(max(close.x,close.y),max(close.z,close.w));
    float extend = max(active*smoothstep(0.34,0.60,home.y),attached*smoothstep(0.082,0.20,home.y));
    float inner = max(max(inside,extend),home.x);
    // A wide, nearly monochrome image still needs graphic evidence.
    // Size alone would classify settings cards and text fields as images.
    float2 span = extent.xz+extent.yw;
    float room = smoothstep(13,21,min(span.x,span.y))*smoothstep(0.32,0.77,home.y);
    inner = max(inner,room*smoothstep(0.10,0.95,volume));
    return float4(inner,max(room,home.y*0.44),home.zw);
}

// Keep two confidences. The core is copied as a whole. At the outline
// the full-resolution pass can separate the object from the local paper.
float4 InkEdges(Interpolated input) : SV_Target {
    float2 p = input.uv, r = tuning.yz*2.0;
    float4 s = tileAt(p);
    float2 x = float2(r.x,0), y = float2(0,r.y);
    float4 a = float4(tileAt(p-x).x,tileAt(p+x).x,tileAt(p-y).x,tileAt(p+y).x);
    float4 b = float4(tileAt(p-2*x).x,tileAt(p+2*x).x,tileAt(p-2*y).x,tileAt(p+2*y).x);
    float4 wide = max(a,b);
    float hole = min(min(wide.x,wide.y),min(wide.z,wide.w));
    float margin = min(min(a.x,a.y),min(a.z,a.w));
    float center = max(hole,min(s.x,margin));
    float nearby = max(max(a.x,a.y),max(a.z,a.w));
    float2 far = float2(10,10)*r;
    float2 u = far*float2(1,-1);
    float2 region = tileAt(p-far).xy+tileAt(p+far).xy+tileAt(p-u).xy+tileAt(p+u).xy
                  + tileAt(p-x*10).xy+tileAt(p+x*10).xy+tileAt(p-y*10).xy+tileAt(p+y*10).xy;
    float solid = smoothstep(0.45,1.4,region.x)*max(s.y*smoothstep(0.44,0.55,s.y),
                  smoothstep(2.72,4.55,region.y)*smoothstep(0.35,0.436,s.y));
    solid = max(solid,smoothstep(4.85,6.00,region.y)*smoothstep(1.5,4.25,region.x));
    center = max(center,solid);
    float diagonal = min(min(tileAt(p-x*2-y*2).x,tileAt(p+x*2+y*2).x),
                         min(tileAt(p-x*2+y*2).x,tileAt(p+x*2-y*2).x));
    center *= max(smoothstep(0.15,0.60,diagonal),smoothstep(0.05,0.38,s.y));

    // Correct the reference at pale thumbnail edges using a nearby plain
    // tile of similar tone. Stop at a change of panel.
    float floorLevel = s.z, best = 0;
    [unroll] for (int ring=0; ring<2; ++ring) {
        float radius = ring==0 ? 4 : 7;
        [unroll] for (int k=0; k<4; ++k) {
            float2 dir = (k<2 ? x : y)*((k%2==0) ? 1.0 : -1.0);
            float4 outer = tileAt(p+dir*radius);
            float support = (1.0-smoothstep(0.0,0.25,outer.x+outer.y)) * (1.0-0.25*ring)
                          * (1.0-smoothstep(0.080,0.103,abs(outer.z-s.z)));
            if (support>best) { best = support; floorLevel = outer.z; }
        }
    }
    // A neighbouring graphic cannot override a confirmed panel. Keep
    // low-confidence boundaries local even when the icon moves by a pixel.
    float outline = max(s.x,nearby)*smoothstep(0.085,0.25,s.y);
    float paper = lerp(s.z,floorLevel,best*smoothstep(0.17,0.33,s.y));
    return float4(center,outline,paper,s.w);
}";
    }
}
