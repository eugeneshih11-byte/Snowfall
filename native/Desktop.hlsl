// Desktop particle projection. Positions and angles come from the fixed-step solver.
cbuffer Params : register(b0) {
    uint2 extent;
    float scale, spacing;
    float sun, sunX, low, opacity;
    float3 light;
    uint dry;
    int2 axis;
    float cutoff;
    uint wet;
    uint firstDisc;
};
struct Disc { float4 sphere; float4 right; float4 up; };
StructuredBuffer<Disc> discs : register(t0);
Texture2D<float2> ice : register(t1);
Texture2D<float2> water : register(t2);
Texture2D<float> density : register(t3);
RWTexture2D<float2> filtered : register(u0);
RWTexture2D<uint> image : register(u1);

struct Vertex {
    float4 pos : SV_Position;
    nointerpolation uint index : INDEX;
};
Vertex project(uint id : SV_VertexID) {
    Vertex o;
    o.index = firstDisc + id / 6;
    float4 s = discs[o.index].sphere;
    uint v = id % 6;
    float2 offset = float2((v==1 || v==4 || v==5) ? 1 : -1,
                           (v==2 || v==3 || v==5) ? 1 : -1);
    float2 p = s.xy + offset * (s.w + .5);
    o.pos = float4(p / extent * float2(2,-2) + float2(-1,1), 0, 1);
    return o;
}
float3 surface(float4 s, float2 at) {
    float2 xy = at - s.xy;
    float zz = (s.w*s.w - xy.y*xy.y) - xy.x*xy.x;
    clip(zz);
    return float3(xy,sqrt(max(0,zz)));
}
float2 snow(Vertex i, out float z : SV_Depth) : SV_Target {
    Disc d = discs[i.index];
    float3 p = surface(d.sphere, i.pos.xy);
    float depth = d.sphere.z + p.z;
    z = saturate(depth / 1024);
    float shade = d.right.w;
    if (d.up.w > 0) {
        float3 n = p / d.sphere.w;
        float u = dot(n,d.right.xyz), v = dot(n,d.up.xyz);
        if (dry) shade += .048*sin(9*u+5*v) + .024*cos(19*v+14*u);
        else {
            float patchY = (v+.16*sin(6*u)+.023*sin(31*u)+.19)*9;
            shade += .07*sin(u*8+v*5)+.035*cos(v*19+u*14)-.115*exp(-patchY*patchY);
        }
    }
    return float2(depth,shade);
}
void liquid(Vertex i, out float2 depth : SV_Target0, out float mass : SV_Target1) {
    float4 s = discs[i.index].sphere;
    float z = surface(s,i.pos.xy).z;
    if (s.z+z <= ice[int2(i.pos.xy)].x) discard;
    depth = float2(s.z+z,0);
    mass = z*1.35;
}
[numthreads(8,8,1)]
void blur(uint3 id : SV_DispatchThreadID) {
    if (any(id.xy >= extent)) return;
    int2 p = id.xy;
    float2 src = ice[p];
    if (src.x > -1e4 && all(id.xy>=2) && all(id.xy+2<extent)) {
        float sum = 2*src.x, weights = 2;
        [unroll] for (int i=-2;i<=2;++i) if(i) {
            float z = ice[p+i*axis].x;
            float t = (z-src.x)/cutoff;
            float w = saturate(1-t*t)*(abs(i)==1 ? 1 : .55);
            weights += w;
            sum += w*z;
        }
        src.x = sum/weights;
    }
    filtered[p] = src;
}
float3 normalAt(Texture2D<float2> layer, int2 p, float z) {
    int2 l=max(p-1,0), h=min(p+1,int2(extent)-1);
    float4 d=float4(layer[int2(l.x,p.y)].x,layer[int2(p.x,l.y)].x,
                    layer[int2(h.x,p.y)].x,layer[int2(p.x,h.y)].x)-z;
    if (dry) d=clamp(d,-2,2);
    else d *= (abs(d)<scale*spacing*1.65);
    return normalize(float3(d.xy-d.zw,2));
}
[numthreads(8,8,1)]
void compose(uint3 id : SV_DispatchThreadID) {
    uint2 p=id.xy;
    if(any(p>=extent)) return;
    float2 s=ice[p];
    float w=wet ? water[p].x : -1e5;
    float4 c=0;
    if (!dry && (any(p==0)||any(p+1>=extent))) { image[p]=0; return; }
    if(s.x > -1e4) {
        float3 n=normalAt(ice,p,s.x);
        float lambert=saturate(dot(n,light)*.63+.48);
        uint noise=(p.x*378551u)^(p.y*999053u);
        float val;
        if(dry) val=s.y*(.78+.27*lambert)+(noise&255)*.00015-.019;
        else val=s.y*(.75+.305*lambert)+.038*pow(saturate(dot(n,float3(-.20,-.45,.87))),18)
                  +.043*((noise%103)/103.-.5);
        float warm=sun*saturate(1-abs(p.x/scale-sunX)/135);
        float amber=sun*low*lambert;
        c=round(clamp(float4(270*val-18+9*warm+43*amber,244*val+4-15*amber,
                         190*val+65-14*warm-68*amber,255),0,255));
    }
    if(w>s.x && opacity>0) {
        float3 n=normalAt(water,p,w);
        float sheen=pow(1-saturate(n.z),3);
        float t=1-exp(-density[p]/(spacing*scale*3.1));
        float hi=pow(saturate(dot(n,float3(-.34,-.46,.82))),48);
        float glow=pow(saturate(dot(n,float3(.29,-.57,.77))),16);
        float lit=.19+.58*saturate(.08-.8*n.y)+.57*sheen+.91*hi+.48*glow;
        float warm=sun*saturate(1-abs(p.x/scale-sunX)/95);
        float alpha=saturate((.32+.5*t+.31*sheen+.5*hi)*opacity);
        float4 liquidColor=float4(10+112*lit*(1+.3*warm)+(19+82*low)*warm,
                                    61+122*lit+10*warm+30*(1-t),102+121*lit+31*(1-t),255);
        c=lerp(c,min(liquidColor,255),alpha);
    }
    uint4 b=uint4(c+.5);
    image[p]=(b.a<<24)|(b.r<<16)|(b.g<<8)|b.b;
}
