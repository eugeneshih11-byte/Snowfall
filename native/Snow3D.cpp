// Snowfall | three-dimensional two-phase position-based solver. Distances
// are DIPs, time in seconds. Y points down, +Z faces the desktop viewer.
// One parcel carries a constant mass, also when compacted, melted or ejected.
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <vector>
#include <random>
#include <limits>
#include <cstdio>
#include <cstring>
#include <stdexcept>
#include <atomic>
#include <condition_variable>
#include <mutex>
#include <thread>
#include <exception>
using namespace std;
using F=float;
struct V {
    F x=0,y=0,z=0;
    V()=default; V(F a,F b,F c):x(a),y(b),z(c){}
    V operator+(V a) const {return {x+a.x,y+a.y,z+a.z};}
    V operator-(V a) const {return {x-a.x,y-a.y,z-a.z};}
    V operator*(F a) const {return {x*a,y*a,z*a};}
    V& operator+=(V a){x+=a.x;y+=a.y;z+=a.z;return *this;}
    V& operator-=(V a){x-=a.x;y-=a.y;z-=a.z;return *this;}
};
static F dot(V a,V b){return a.x*b.x+a.y*b.y+a.z*b.z;}
static F norm2(V a){return dot(a,a);}
static F len(V a){return sqrtf(norm2(a));}
static V cross(V a,V b){return {a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x};}
static V limited(V x,F m){F n=norm2(x);return n>m*m?x*(m/sqrtf(n)):x;}
static F sat(F x){return clamp(x,0.f,1.f);}
static F sq(F x){return x*x;}
static F cube(F x){return x*x*x;}
static constexpr F pi=3.14159265f;
// Persistent workers per live 3D scene. The caller participates, small passes
// run inline, and no worker spins while the overlay is paused. A pass ends
// before its captured data can be reused by the next stage of the solver.
class SceneJobs {
    mutex gate;
    condition_variable start,finish;
    vector<thread> workers;
    atomic<int> cursor{0};
    int remaining=0,total=0;
    unsigned generation=0;
    bool ending=false,initialized=false;
    void* capture=nullptr;
    void (*call)(void*,int)=nullptr;
    exception_ptr error;
    void help(){
        try{
            for(;;){
                int k=cursor.fetch_add(1,memory_order_relaxed);
                if(k>=total)break;
                call(capture,k);
            }
        }catch(...){
            lock_guard<mutex> lock(gate);
            if(!error)error=current_exception();
        }
    }
    void threadMain(){
        unsigned seen=0;
        unique_lock<mutex> lock(gate);
        for(;;){
            start.wait(lock,[&]{return ending||seen!=generation;});
            if(ending)return;
            seen=generation;
            lock.unlock();help();lock.lock();
            if(--remaining==0)finish.notify_one();
        }
    }
public:
    ~SceneJobs(){
        {lock_guard<mutex> lock(gate);ending=true;}
        start.notify_all();
        for(auto& t:workers)t.join();
    }
    template<class Body> void run(int count,bool enabled,Body body){
        if(count<2||!enabled){for(int k=0;k<count;k++)body(k);return;}
        if(!initialized){
            initialized=true;workers.reserve(3);
            int n=min(3,int(thread::hardware_concurrency())/3);
            try{for(int k=0;k<n;k++)workers.emplace_back(&SceneJobs::threadMain,this);}
            catch(const system_error&){/* keep the workers we could start */}
        }
        if(workers.empty()){for(int k=0;k<count;k++)body(k);return;}
        {
            lock_guard<mutex> lock(gate);
            total=count;capture=&body;cursor=0;remaining=int(workers.size());error=nullptr;
            call=[](void* ctx,int k){(*static_cast<Body*>(ctx))(k);};
            generation++;
        }
        start.notify_all();help();
        unique_lock<mutex> lock(gate);
        finish.wait(lock,[this]{return remaining==0;});
        if(error)rethrow_exception(error);
    }
};
struct Frame {
    F dt,gravity,settle,depth,spacing,cohesion,viscosity,flow,heat,melt,alpha;
    F sun,sx,sy,storm,axis,width,wind,limit,friction,strength,throwGain,maxRadius;
    F x,y,dragX,dragY,turn,pitch,flakes,speed,dropSize;
    int loops,grab,merge,mode,reset,drains,gate,fast,noWater,noSun,noStorm;
    F side,jolt;
    int shakeKey;F shakeSpeed,lowSun;
};
struct Flight {
    F y,r,vx,vy,spin,angle,loose,z,vz,wx,wy,inset;
};
struct Ledge {F x0,x1,y,z0,z1,base,span;int key;};
struct Grain {
    V x,v,before,dp,grad;
    F T=0,lambda=0,rho=0,gg=0,age=0,pack=0;
    int bed=0,castFrom=0; uint32_t id=0; bool water=false,dead=false;
};
struct Globe {
    V x,v,omega,axis{1,0,0},up{0,1,0};
    F r=1,warm=0,age=0,ground=0,volumeOffset=0;int count=0,id=0,bed=0,castFrom=0;
};
struct Pair { int i,j; };
struct Face { F x,y,r,vx,vy,z,vz;int key; };
struct Stats {
    int snow,water,balls,packed,added,west,east,broken,merged,thawed,live,steps,exported,removed;
    F time,zmin,zmax,press,energy;
};
class Sim {
public:
    F W,H,D,d,wd,h,h2,invh2,k0,t=0,accum=0,source=0,stroke=0,px=-999,py=-999;
    F contactOffset=0,gripX=0,gripY=0;
    V handVelocity;
    int nx,ny,nz,held=0,rolling=0,seq=0,parcel=0;
    int bottle=0;
    Frame a{};
    Stats s{};
    vector<Grain> g;
    vector<Globe> b;
    vector<Flight> departures;
    vector<Ledge> ledges;
    struct SupportMotion {int key;F sampled,speed;};
    vector<SupportMotion> supports;
    SceneJobs jobs;
    // A pair belongs to its rightmost cell. Even bands touch only their
    // own cells and the last column of the odd band to the left, and vice
    // versa. This keeps equal-and-opposite updates race-free without locks.
    struct Band {vector<int> cells;vector<Pair> dry,wet;};
    vector<Band> bands;
    size_t pairCount=0,liquidCount=0;
    vector<int> grid,next;
    mt19937 random{7613};
    F rnd(){return (random()>>8)*(1.f/16777216);}
    F signedRand(){return rnd()*2-1;}
    Sim(F w,F height,F depth,F spacing):W(w),H(height),D(depth),d(spacing){
        wd=d*.795f;h=2.03f*d;h2=h*h;invh2=1/h2;
        k0=315.f/(64*pi)*cube(wd/h);
        nx=int(W/h)+5;ny=int((H+160)/h)+6;nz=int(D/h)+5;
        grid.resize(size_t(nx)*ny*nz,-1);
        bands.resize((nx+1)/2);
    }
    F radius(int count)const{return d*.535f*cbrtf(float(max(1,count)));}
    int units(F r)const{return max(1,int(.5f+cube(r/(d*.535f))));}
    F bottom()const{return H;}
    // A packed ball reserves its full particle count before it can burst.
    // The ledger includes previous arrivals in this frame, unlike s.live.
    static constexpr int BallLimit=32, ParcelLimit=65536, IncomingLimit=24576;
    bool room(int count) const {
        const auto live=int64_t(s.added)-s.west-s.east-s.removed-s.exported;
        return count>0&&live+count<=ParcelLimit;
    }
    bool canSpawn(int count)const{return b.size()<BallLimit&&room(count);}
    bool add(V x,V v,bool water=false,bool fresh=true){
        if(fresh&&!room(1))return false;
        Grain p;p.x=p.before=x;p.v=v;p.water=water;p.id=++parcel;p.T=rnd()*.23f;
        g.push_back(p);s.added+=fresh?1:0;return true;
    }
    Globe& ball(V x,V v,int count,bool fresh=true){
        Globe q;q.x=x;q.v=v;q.id=++seq;q.count=count;q.r=radius(count);
        b.push_back(q);s.added+=fresh?count:0;return b.back();
    }
    bool spawn(V x,V velocity,int count){
        if(!canSpawn(count))return false;
        ball(x,velocity,count);
        return true;
    }
    F packedRadius(const Globe& q)const{
        if(q.volumeOffset==0)return radius(q.count);
        return cbrtf(max(1.f,cube(d*.535f)*q.count+q.volumeOffset));
    }
    bool arrive(const Flight& f,bool rebound=false){
        if(!(f.r>=1&&f.r<=98&&f.r*2+4<W&&f.r*2<H&&f.y>=-6&&f.y<=1.02f&&
             fabsf(f.vx)<=2300&&fabsf(f.vy)<=4200&&fabsf(f.spin)<=2000&&fabsf(f.angle)<=7&&
             f.z>=0&&f.z<=1&&fabsf(f.vz)<=2000&&fabsf(f.wx)<=2000&&fabsf(f.wy)<=2000&&
             f.loose>=0&&f.loose<=4000000&&f.inset>=0&&f.inset<W*.5f&&
             (rebound||fabsf(f.vx)>=24)))return false;
        const int count=units(f.r);
        if(!canSpawn(count)||(!rebound&&count>IncomingLimit))return false;
        F pad=min(f.r,D*.48f);
        F x=f.inset>0?(f.vx>0?W-f.r-f.inset:f.r+f.inset):(f.vx>0?f.r+1:W-f.r-1);
        auto& q=ball({x,min(f.y*H,H-f.r),clamp(D*f.z,pad,D-pad)},
                     {f.vx,f.vy,f.vz},count);
        // Preserve the exact incoming radius even at different grain spacings.
        q.volumeOffset=cube(f.r)-cube(d*.535f)*q.count;
        q.r=f.r;q.omega={f.wx,f.wy,f.spin};
        q.axis={cosf(f.angle),sinf(f.angle),0};q.up={-q.axis.y,q.axis.x,0};
        return true;
    }
    void lattice(V lower,V extent,bool wet){
        F gap=wet?wd:d;
        for(F y=lower.y+gap*.5f;y<lower.y+extent.y;y+=gap)
        for(F z=lower.z+gap*.5f;z<lower.z+extent.z;z+=gap)
        for(F x=lower.x+gap*.5f;x<lower.x+extent.x;x+=gap)
            add(V(x,y,z)+V(signedRand(),signedRand(),signedRand())*(gap*.025f),{},wet);
    }
    void setLedges(const Ledge* l,int n){
        if(n==int(ledges.size())&&(!n||memcmp(l,ledges.data(),n*sizeof(Ledge))==0))return;
        // Keep material in world coordinates. A surface can push up and
        // apply a bounded tangential impulse, but it cannot pull down.
        struct Move {int key;F y,dy,carry,impulse;bool split;};
        vector<Move> moves;
        vector<SupportMotion> active;
        for(int j=0;j<n;j++){
            const auto& edge=l[j];
            if(any_of(active.begin(),active.end(),[&](const SupportMotion& m){return m.key==edge.key;}))continue;
            auto old=find_if(ledges.begin(),ledges.end(),[&](const Ledge& e){return e.key==edge.key;});
            auto prior=find_if(supports.begin(),supports.end(),[&](const SupportMotion& m){return m.key==edge.key;});
            SupportMotion motion{edge.key,t,0};
            if(prior!=supports.end())motion=*prior;
            if(old!=ledges.end()){
                F dx=fabsf(edge.span-old->span)<.6f?edge.base-old->base:0,dy=edge.y-old->y;
                F dt=clamp(t-motion.sampled,.012f,.085f);
                if(t-motion.sampled>.15f)motion.speed=0;
                F gravity=1420*a.gravity,cap=.64f*gravity*dt;
                F carry=0,dv=0;
                if(dx||dy||old->span!=edge.span){
                    F start=motion.speed;
                    motion.sampled=t;
                    motion.speed+=clamp(clamp(dx/dt,-95.f,95.f)-start,-cap,cap);
                    carry=clamp((start+motion.speed)*.5f*dt,min(0.f,dx),max(0.f,dx));
                    if(fabsf(dx)<=.5f*cap*dt)carry=dx;
                    dv=clamp(dx/dt*.22f,-cap*.42f,cap*.42f);
                }
                bool split=dy>max(fabsf(dx)>2*fabsf(dy)?4.f:.8f,.5f*gravity*dt*dt)||dy< -max(18.f,dt*540);
                if(split)motion.speed=0;
                moves.push_back({edge.key,old->y,dy,carry,dv,split});
            }
            active.push_back(motion);
        }
        auto move=[&](V& p,V& v,int& key,bool ball,bool wet){
            if(key<=0)return;
            auto m=find_if(moves.begin(),moves.end(),[&](const Move& e){return e.key==key;});
            if(m==moves.end()||m->split){key=0;return;}
            if((!ball&&fabsf(v.y)>82)||p.y>m->y+.5f||p.y<m->y-a.limit-a.maxRadius-4){key=0;return;}
            F x=p.x+(ball?0:m->carry*(wet?.14f:1.f));
            for(int j=0;j<n;j++)if(l[j].key==key&&x>=l[j].x0&&x<=l[j].x1&&p.z>=l[j].z0&&p.z<=l[j].z1){
                p.x=x;p.y+=min(0.f,m->dy);
                if(ball)v.x+=m->impulse;
                return;
            }
            if(!ball)v.x+=m->impulse;
            key=0;
        };
        for(auto& p:g)move(p.x,p.v,p.bed,false,p.water);
        for(auto& q:b)if(q.bed>0){
            move(q.x,q.v,q.bed,true,false);
            if(!q.bed)q.ground=0;
        }
        supports.swap(active);
        ledges.clear();if(n)ledges.assign(l,l+n);
    }
    int cell(V p)const{
        int x=clamp(int(p.x/h)+2,1,nx-2),y=clamp(int((p.y+160)/h)+2,1,ny-2),z=clamp(int(p.z/h)+2,1,nz-2);
        return x+nx*(y+ny*z);
    }
    void neighbors(){
        for(auto& band:bands){
            for(int k:band.cells)grid[k]=-1;
            band.cells.clear();band.dry.clear();band.wet.clear();
        }
        next.resize(g.size());
        for(int i=0;i<int(g.size());i++){
            auto& p=g[i];if(p.dead)continue;
            int c=cell(p.x);
            if(grid[c]<0)bands[(c%nx)/2].cells.push_back(c);
            next[i]=grid[c];grid[c]=i;
        }
        // Enumerate each cell pair once. Skip all empty cell pairs before
        // entering the particle loop, including the empty sky above a ledge.
        const F dryRange=2.04f*d*d;
        jobs.run(int(bands.size()),g.size()>=2300,[&](int index){
            auto& band=bands[index];
            for(int c:band.cells){
                int heads[13],used=0;
                for(int z=-1;z<=1;z++)for(int y=-1;y<=1;y++){
                    const int k=c+nx*(y+ny*z);
                    if(grid[k-1]>=0)heads[used++]=grid[k-1];
                    if((z<0||(!z&&y<0))&&grid[k]>=0)heads[used++]=grid[k];
                }
                for(int i=grid[c];i>=0;i=next[i]){
                    const auto& p=g[i];
                    for(int j=-1;j<used;j++){
                        for(int m=j<0?next[i]:heads[j];m>=0;m=next[m]){
                            const auto& q=g[m];
                            bool liquid=p.water&&q.water;
                            if(norm2(p.x-q.x)<(liquid?h2:dryRange))
                                (liquid?band.wet:band.dry).push_back({i,m});
                        }
                    }
                }
            }
        });
        pairCount=liquidCount=0;
        for(auto& b:bands){pairCount+=b.dry.size()+b.wet.size();liquidCount+=b.wet.size();}
    }
    template<class Body> void contacts(size_t count,Body body){
        if(!count)return;
        for(int offset=0;offset<2;offset++)
            jobs.run((int(bands.size())+1-offset)/2,count>=26000,
                     [&](int k){body(bands[k*2+offset]);});
    }
    // A terrain surface only emits the mass of the current snowfall.
    // Actual support and the evolving surface are resolved by the grains.
    F snowAt(F x,F y){
        F f=(x-a.axis+.14f*(y-H))/max(2.f,a.width);
        return sq(max(0.f,1-.5f*f*f))*a.storm;
    }
    void precipitation(F dt){
        if(a.mode||a.settle<=0||a.sun>0)return;
        F total=W;
        for(auto& e:ledges)total+=max(0.f,e.x1-e.x0);
        source+=dt*total*D/(d*d*d)*a.settle*(.46f+1.63f*a.storm);
        while(source>=1){
            if(!room(1)){source-=floorf(source);break;}
            source--;
            F at=rnd()*total,x=at,y=H;int bed=-1;
            if(at>=W){
                at-=W;
                for(auto& e:ledges){
                    F size=e.x1-e.x0;
                    if(at<size){x=e.x0+at;y=e.y;bed=e.key;break;}
                    at-=size;
                }
            }
            if(x>W||x<0||rnd()*(.46f+1.63f*a.storm)>.46f+1.63f*snowAt(x,y))continue;
            F z=d*.5f+rnd()*(D-d);
            F top=y;
            for(auto& p:g)if(!p.dead&&p.x.y<=y&&p.x.y>y-a.limit-2*d&&fabsf(p.x.x-x)<1.13f*d&&fabsf(p.x.z-z)<1.13f*d)
                top=min(top,p.x.y-.5f*d);
            if(y-top>=a.limit-d*.18f||top<d*.7f)continue;
            F height=1.6f*d+rnd()*3*d;
            if(bed==-1&&rnd()<.035f)height+=H*rnd()*.6f;
            F wind=snowAt(x,y)*a.wind*24*signedRand();
            add({x,top-height,z},{wind,16*a.speed,signedRand()*7});
            g.back().bed=bed;
        }
    }
    void breakBall(Globe& q,V normal,F speed){
        int m=q.count; if(!m)return;
        F r=q.r,scale=min(450.f,speed*.44f);
        for(int k=0;k<m;k++){
            V n;
            do{n={signedRand(),signedRand(),signedRand()};}while(norm2(n)>1||norm2(n)<1e-4f);
            V offset=n*(r*1.08f);
            V v=q.v*.32f+cross(q.omega,offset)*.38f+n*scale;
            v+=normal*(scale*(.09f+.58f*rnd())-min(0.f,dot(v,normal))*1.32f);
            V start=q.x+offset;
            start.x=clamp(start.x,.5f*d,W-d*.5f);start.y=min(H-d*.5f,start.y);start.z=clamp(start.z,.5f*d,D-.5f*d);
            add(start,v,false,false);
        }
        if(held==q.id)held=0;
        q.count=0;s.broken++;
    }
    F toughness(F r,F softness=0){
        F drop=clamp(2400.f/max(1.f,r),70.f,180.f)+.8f*softness;
        return a.strength*sqrtf(2840*drop);
    }
    int rollingLimit(F bed)const{
        // Leave a visible, reachable part of a ball at the top of the desktop.
        // Excess powder stays on the ledge rather than removing support.
        return units(min(a.maxRadius,max(5.f,bed*.70f)));
    }
    void pushControl(F x,F y,F dt){
        F dx=x-px;stroke=max(0.f,stroke-dt);
        if(a.grab!=held){
            for(auto& q:b)if(q.id==held)q.v=limited(q.v*a.throwGain,1650);
            held=a.grab;rolling=0;stroke=0;
            // The last bit of a throw must not be interpreted as a new push.
            px=x;py=y;return;
        }
        const bool moving=fabsf(dx)>.10f;
        if(!held&&(moving||(stroke>0&&rolling))&&x>=0&&px>=0){
            int key=0;F bed=H,score=1e8f;
            auto mark=[&](int k,F y){
                F distance=y-py;
                if(distance>=-4&&distance<=a.limit+a.maxRadius+8&&distance<score){score=distance;key=k;bed=y;}
            };
            mark(-1,H);
            for(auto& e:ledges)if(px>=e.x0&&px<=e.x1)mark(e.key,e.y);
            if(key&&y<=bed+5&&y>=bed-a.limit-a.maxRadius-8){
                Globe* target=nullptr;F best=1e8f;
                for(auto& q:b){
                    if(!q.count||q.ground<=0||q.bed!=key||py<q.x.y-q.r-10)continue;
                    bool driving=stroke>0&&rolling==q.id;
                    if(!moving&&!driving)continue;
                    F gap=fabsf(q.x.x-px)-q.r;
                    if(gap>(driving?112:15))continue;
                    F cost=gap-(driving?160.f:0.f);
                    if(cost<best){best=cost;target=&q;}
                }
                if(!target&&moving&&stroke<=0&&b.size()<BallLimit){
                    // The cursor sees the front of a projected 3D surface.
                    // Prefer the exposed grains; don't seed from the air, water
                    // or another window behind the selected strip.
                    int index=-1;F cost=1e8f;
                    for(int i=0;i<int(g.size());i++){
                        auto& p=g[i];
                        if(p.water||p.dead||p.bed!=key||p.age<.06f||fabsf(p.x.x-px)>12||
                           p.x.y>bed||p.x.y<bed-a.limit-d||fabsf(p.v.y)>82||py<p.x.y-15)continue;
                        F w=p.x.y+.23f*fabsf(p.x.x-px)+.27f*(D-p.x.z);
                        if(w<cost){cost=w;index=i;}
                    }
                    if(index>=0){
                        V seed=g[index].x;int count=0,budget=rollingLimit(bed);
                        for(auto& p:g)if(!p.water&&!p.dead&&p.bed==key&&norm2(p.x-seed)<sq(2.72f*d)&&
                           p.x.y<=bed+1&&fabsf(p.v.y)<110&&count<budget){p.dead=true;count++;}
                        seed.y=min(seed.y-radius(count)*.75f,bed-radius(count));
                        target=&ball(seed,{},count,false);target->ground=.06f;target->bed=key;
                    }
                }
                if(target){
                    // Keep the initial contact continuous, then roll the
                    // centre under the hand. The hand can brake as well as
                    // push, but only while it is still over the snow.
                    if(rolling!=target->id||stroke<=0)
                        contactOffset=clamp(target->x.x-px,-target->r,target->r);
                    contactOffset*=expf(-fabsf(dx)/31.f);
                    F error=px+contactOffset-target->x.x;
                    F goal=clamp(dx/dt+clamp(error*34.f,-540.f,540.f),-1550.f,1550.f);
                    F budget=dt*55500.f/(1+.27f*sq(target->r/43));
                    F dv=clamp((goal-target->v.x)*.86f,-budget,budget);
                    target->v.x+=dv;
                    target->omega.z+=dv/target->r;
                    rolling=target->id;
                    // No renewal on a stationary pointer. Leaving the
                    // support or lifting the pointer permits free coasting.
                    if(moving)stroke=.115f;
                }
            }
        }
        px=x;py=y;
    }
    void collideBalls(){
        for(int i=0;i<int(b.size());i++)for(int j=i+1;j<int(b.size());j++){
            auto& p=b[i];auto& q=b[j];
            if(!p.count||!q.count)continue;
            V delta=q.x-p.x;
            F dist=len(delta),overlap=p.r+q.r-dist;
            if(overlap<=0)continue;
            V n=dist>.0001f?delta*(1/dist):V(1,0,0);
            F approach=dot(p.v-q.v,n);
            if(approach>max(toughness(p.r),toughness(q.r))){
                breakBall(p,n*(-1),approach);breakBall(q,n,approach);continue;
            }
            F f=F(p.count)/(p.count+q.count);
            if(a.merge&&max(p.r,q.r)>1.2f*min(p.r,q.r)&&approach<370&&p.id!=held&&q.id!=held&&
               radius(p.count+q.count)<=a.maxRadius*1.32f){
                p.x=p.x*f+q.x*(1-f);p.v=p.v*f+q.v*(1-f);
                p.omega=p.omega*f+q.omega*(1-f);
                p.count+=q.count;p.volumeOffset+=q.volumeOffset;p.r=packedRadius(p);q.count=0;s.merged++;continue;
            }
            p.x-=n*(overlap*(1-f));q.x+=n*(overlap*f);
            if(approach>0){p.v-=n*(approach*1.13f*(1-f));q.v+=n*(approach*1.13f*f);}
        }
    }
    F lowLight(V pos) const{
        if(a.lowSun<=0)return 0;
        F dx=(pos.x-a.sx)/max(65.f,W*.142f),dy=(H-pos.y)/max(86.f,H*.36f);
        return a.lowSun/sq(1+dx*dx+dy*dy);
    }
    void spheres(F dt){
        for(auto& q:b){
            if(!q.count)continue;
            F r=q.r;q.age+=dt;
            if(a.sun>0){
                F dx=q.x.x-a.sx;
                F exposure=sat(1-(sqrtf(dx*dx+sq(q.x.y-a.sy))-q.r-13)/110);
                F dr=dt*a.sun*a.melt*(2.2f+1.9f/(1+sq(dx/(W*.24f)))+24*a.heat*sq(exposure));
                dr+=dt*a.melt*8*lowLight(q.x);
                q.warm+=dr*3*q.count/max(r,1.f);
                while(q.warm>=1&&q.count){
                    q.warm-=1;q.count--;s.thawed++;
                    if(a.noWater){s.removed++;continue;}
                    F th=rnd()*pi*2;
                    V offset(cosf(th)*r*.67f,r*.75f,sinf(th)*r*.67f);
                    add(q.x+offset,q.v*.72f+cross(q.omega,offset)*.2f,true,false);
                }
                if(!q.count)continue;
                q.r=r=packedRadius(q);
            }
            bool grip=held==q.id;
            q.ground=max(0.f,q.ground-dt);
            q.v.y+=1420*a.gravity*dt;
            q.v.x+=1420*a.side*dt;
            if(grip){
                V dest(a.dragX,a.dragY,D*.5f);
                // A moving anchor needs velocity feed-forward. Interpolate
                // across solver ticks instead of jumping to the last sample.
                V error=dest-q.x-handVelocity*dt;
                V aim=limited(error*34.f,1180)+handVelocity;
                q.v+=limited((aim-q.v)*.87f,dt*59000);
                q.ground=0;q.bed=0;
            }
            q.v=limited(q.v,1900);
            V last=q.x;
            q.x+=q.v*dt;
            if(q.x.x<r||q.x.x>W-r){
                F sign=q.x.x<r?1.f:-1.f;
                F speed=-q.v.x*sign;
                if(!a.mode&&!grip&&a.gate==-sign&&speed>=24&&departures.size()<16&&
                   q.x.y>=-6*H&&r>=1&&r<=98&&fabsf(q.omega.z)<=2000){
                    F fraction=sat(((sign>0?r:W-r)-last.x)/(q.x.x-last.x));
                    F y=last.y+(q.x.y-last.y)*fraction;
                    departures.push_back({y/H,r,q.v.x,q.v.y,q.omega.z,atan2f(q.axis.y,q.axis.x),
                                          0,sat(q.x.z/D),q.v.z,q.omega.x,q.omega.y,0});
                    s.exported+=q.count;q.count=0;continue;
                }
                q.x.x=sign>0?r:W-r;
                if(speed*1.07f>.92f*toughness(r)){breakBall(q,V(sign,0,0),speed);continue;}
                if(speed>0)q.v.x=sign*speed*.07f;
            }
            F padding=min(r,D*.48f);
            if(q.x.z<padding||q.x.z>D-padding){
                q.x.z=clamp(q.x.z,padding,D-padding);q.v.z*=-.11f;
            }
            F floor=H;int bed=-1;
            if(grip)q.castFrom=0;
            for(auto& e:ledges)if(q.castFrom!=e.key&&e.y<floor&&e.y>0&&q.x.x>=e.x0&&q.x.x<=e.x1&&
                q.x.z>=e.z0&&q.x.z<=e.z1&&last.y+r<=e.y+.45f&&q.v.y>=0){floor=e.y;bed=e.key;}
            F contact=0,support=0;V reaction;
            if(q.x.y+r>=floor){
                if(!grip&&q.v.y>=toughness(r)){q.x.y=floor-r;breakBall(q,V(0,-1,0),q.v.y);continue;}
                q.x.y=floor-r;q.v.y=min(0.f,q.v.y);contact=1;q.bed=bed;q.castFrom=0;
            }
            // A held ball can be rolled against a surface, too. Lifting it
            // above the supporting grains disengages the ground constraint.
            bool pressing=grip&&a.dragY>=q.x.y-.35f*r;
            int limit=rollingLimit(floor),picked=0,hits=0;
            for(auto& p:g){
                if(p.dead||(q.castFrom&&p.bed==q.castFrom)||(p.castFrom&&p.castFrom==q.bed))continue;
                F grain=(p.water?wd:d)*.5f;
                V diff=p.x-q.x;F dist2=norm2(diff);
                if(dist2>=sq(r+grain)||dist2<1e-8f)continue;
                F dist=sqrtf(dist2);V n=diff*(1/dist);
                if(!p.water&&n.y>.2f){
                    if(p.x.y<floor&&floor-p.x.y>0&&floor-p.x.y<=a.limit+6&&q.x.y>=floor-1.9f*r-a.limit){
                        if(!grip&&q.v.y>toughness(r,floor-p.x.y)){
                            q.count+=picked;picked=0;
                            breakBall(q,n*(-1),q.v.y);break;
                        }
                        hits++;support=max(support,(r+grain-dist)*n.y);
                    }
                    if((!grip||pressing)&&q.count+picked<limit&&fabsf(q.v.x)>18&&fabsf(q.v.y)<200&&
                       fabsf(p.v.y)<140&&n.x*q.v.x>=-32&&
                       rnd()<sat((fabsf(q.v.x)+22)*dt/d*.83f)){
                        p.dead=true;picked++;continue;
                    }
                }
                V surface=q.v+cross(q.omega,n*r);
                F penetration=r+grain-dist;
                F closing=max(0.f,dot(surface-p.v,n));
                F impulse=(p.water?.80f:.58f)*closing;
                p.x+=n*min(penetration,grain*.94f);
                p.v+=n*impulse;
                reaction-=n*impulse;
            }
            if(!q.count)continue;
            q.v+=reaction*(1.f/q.count);
            if(picked){
                F factor=F(q.count)/(q.count+picked);
                q.count+=picked;q.r=packedRadius(q);q.v.x*=factor;q.v.z*=factor;
                q.omega=q.omega*(factor*r/q.r);
                q.x.y=min(q.x.y,floor-q.r);
            }
            if(hits&&support>0&&(!grip||pressing)){
                contact=1;
                q.x.y-=min(support*.64f,d*.35f);
                q.v.y=min(q.v.y,0.f);
                q.bed=bed;q.castFrom=0;
            }
            if(contact&&(!grip||pressing)){
                q.ground=.052f;
                if(grip)q.omega.z+=.91f*(q.v.x/q.r-q.omega.z);
                V slip(q.v.x-q.omega.z*q.r,0,q.v.z+q.omega.x*q.r);
                V friction=limited(slip*(-1.f/3.5f),dt*1420*a.gravity*1.18f);
                q.v+=friction;q.omega+=cross(V(0,1,0),friction)*(2.5f/q.r);
                F drag=dt*a.friction*(rolling==q.id&&stroke>0?45:105);
                q.v.x-=clamp(q.v.x,-drag,drag);q.v.z-=clamp(q.v.z,-drag,drag);
                q.v.x/=1+dt*(.66f+.0014f*fabsf(q.v.x));q.v.z/=1+dt*1.8f;
            }
            if(q.ground<=0)q.bed=0;
            q.omega=q.omega*(1/(1+dt*(grip?2.f:.31f)));
            // Advect an orthonormal material basis with angular velocity.
            V rotation=q.omega*dt;
            q.axis+=cross(rotation,q.axis);q.axis=q.axis*(1/max(.001f,len(q.axis)));
            q.up+=cross(rotation,q.up);q.up-=q.axis*dot(q.axis,q.up);q.up=q.up*(1/max(.001f,len(q.up)));
        }
        collideBalls();
        b.erase(remove_if(b.begin(),b.end(),[](const Globe& q){return !q.count;}),b.end());
    }
    void project(Grain& p,F radius){
        p.x.x=clamp(p.x.x,radius,W-radius);
        p.x.z=clamp(p.x.z,radius,D-radius);
        if(p.x.y>=H-radius){p.x.y=H-radius;p.bed=-1;p.castFrom=0;}
        if(p.x.y<-140)p.x.y=-140;
        for(auto& e:ledges){
            if(p.castFrom==e.key||p.x.x<e.x0||p.x.x>e.x1||p.x.z<e.z0||p.x.z>e.z1)continue;
            // The front lip of a ledge has a row of drainage gaps. Powder
            // bridges them until it melts. Free liquid can spill in Z as
            // well as over either lateral end of the window.
            if(p.water&&p.x.z>e.z1-d*1.05f)continue;
            if(p.before.y<=e.y-radius+.35f&&p.x.y>e.y-radius){
                p.x.y=e.y-radius;p.bed=e.key;p.castFrom=0;
            }
        }
        if(a.mode==1){
            // A finite-depth rock splits the stream in the inspection tank.
            V o(W*.54f,H-5,D*.50f);
            V u=p.x-o;F r=19+radius;
            if(norm2(u)<sq(r))p.x=o+u*(r/max(.0001f,len(u)));
            if(t<2.1f&&p.water&&p.before.x<W*.318f)
                p.x.x=min(p.x.x,W*.318f-radius);
        }
    }
    void predict(F dt){
        for(auto& p:g){
            if(p.dead)continue;
            p.age+=dt;
            if(!p.water&&a.sun>0){
                F dx=p.x.x-a.sx,dy=p.x.y-a.sy;
                F heat=a.sun*a.melt;
                F sunward=1/(1+sq(dx/(W*.21f)));
                F close=sat(1-sqrtf(dx*dx+dy*dy)/105);
                p.T+=dt*heat*(.078f+.138f*sunward+1.25f*sq(close)*a.heat);
                // Vary exposure across grains so the illuminated edge
                // retreats progressively instead of thawing a whole row.
                F exposure=.48f+.52f*((p.id*2654435761u)>>24)/255.f;
                p.T+=dt*a.melt*lowLight(p.x)*4.85f*exposure;
                if(p.T>=1){
                    s.thawed++;
                    if(a.noWater){p.dead=true;s.removed++;continue;}
                    p.water=true;p.bed=0;
                }
            }
            p.before=p.x;
            p.v.y+=dt*1420*a.gravity*(p.water?1.f:.997f);
            if(a.side!=0){
                F shear=a.side;
                if(!p.water&&p.bed)shear-=clamp(shear,-.26f*a.gravity,.26f*a.gravity);
                p.v.x+=dt*1420*shear;
            }
            if(!p.water&&p.age<.55f){
                p.v.x+=dt*a.wind*snowAt(p.x.x,p.x.y)*42;
                p.v=p.v*(1/(1+.55f*dt));
            }
            if(p.water&&p.x.y>H-1.4f*d&&a.drains){
                F side=clamp((p.x.x-W*.5f)/max(d,W*.08f),-1.f,1.f);
                p.v.x+=dt*(a.flow*.85f*side-p.v.x)*3.3f;
            }
            if(p.water&&p.x.y<H-2*d)for(auto& e:ledges){
                if(p.x.x>=e.x0&&p.x.x<=e.x1&&p.x.y<e.y&&p.x.y>e.y-2.2f*d)
                    p.v.z+=dt*(a.flow*.30f-p.v.z)*4.1f;
            }
            if(p.water&&(fabsf(p.v.y)>95||p.v.x*p.v.x>7000))p.bed=0;
            p.x+=limited(p.v,1550)*dt;
            project(p,(p.water?wd:d)*.5f);
        }
    }
    // Density >= rest density activates the unilateral incompressibility
    // constraint. Each pair contributes equal and opposite corrections.
    void constraints(){
        const F rest=wd/d;
        for(auto& p:g){
            p.dp=V();
            if(p.water){p.rho=k0;p.grad=V();p.gg=0;}
        }
        contacts(liquidCount,[&](Band& band){
          for(auto pair:band.wet){
            auto& p=g[pair.i];auto& q=g[pair.j];
            V delta=p.x-q.x;F rr=norm2(delta);
            F w=max(0.f,1-rr*invh2),u=k0*w*w;
            p.rho+=u*w;q.rho+=u*w;
            V grad=delta*(-6*invh2*u);
            p.grad+=grad;q.grad-=grad;
            F n=norm2(grad);p.gg+=n;q.gg+=n;
          }
        });
        if(liquidCount)for(auto& p:g)if(p.water){
            F pressure=max(p.rho-1,0.f);
            p.lambda=-pressure/(norm2(p.grad)+p.gg+.02f*invh2);
            s.press=max(s.press,pressure);
        }
        contacts(pairCount,[&](Band& band){
          for(auto pair:band.wet){
            auto& p=g[pair.i];auto& q=g[pair.j];
            V delta=p.x-q.x;
            F rr=norm2(delta);
            if(rr<1e-12f){delta=V(.00011f,.0002f,.00017f);rr=norm2(delta);}
            F w=max(0.f,1-rr*invh2);
            V dp=delta*(-6*invh2*k0*w*w*(p.lambda+q.lambda));
            // A short-range core suppresses pairing at a free surface.
            if(rr<sq(wd*.76f))dp+=delta*(.38f*(wd*.76f/sqrtf(rr)-1));
            else if(rr>sq(wd)&&rr<sq(wd*1.62f))
                dp-=delta*(.0014f*a.viscosity*(1-rr*invh2));
            p.dp+=dp;q.dp-=dp;
          }
          for(auto pair:band.dry){
            auto& p=g[pair.i];auto& q=g[pair.j];
            if((p.castFrom&&p.castFrom==q.bed)||(q.castFrom&&q.castFrom==p.bed))continue;
            V delta=p.x-q.x;
            F rr=norm2(delta);
            if(rr<1e-12f){delta=V(.00011f,.0002f,.00017f);rr=norm2(delta);}
            if(rr>sq(d*1.14f))continue;
            F dist=sqrtf(rr);
            bool snow=!p.water&&!q.water;
            F gap=d*(snow?1-.045f*(p.pack+q.pack):(.5f+.5f*rest));
            F overlap=gap-dist;
            V n=delta*(1/dist);
            if(overlap>0){
                V dp=n*(overlap*(snow?.31f:.36f));
                if(snow){
                    V change=(p.x-p.before)-(q.x-q.before);
                    V shear=change-n*dot(change,n);
                    dp-=limited(shear*.28f,overlap*.31f*a.friction);
                    if(overlap>.115f*d){p.pack=min(1.f,p.pack+.016f);q.pack=min(1.f,q.pack+.016f);}
                }
                p.dp+=dp;q.dp-=dp;
                if(p.bed&&!q.bed&&n.y>.27f)q.bed=p.bed;
                if(q.bed&&!p.bed&&n.y<-.27f)p.bed=q.bed;
            }else if(snow&&dist<gap*1.14f&&norm2(p.v-q.v)<4900){
                // Short-range wet-snow cohesion. High strain breaks a bond.
                F bond=.052f*a.cohesion*(1+.31f*(p.T+q.T));
                V dp=n*(overlap*bond);
                p.dp+=dp;q.dp-=dp;
            }
          }
        });
        for(auto& p:g)if(!p.dead){
            p.x+=limited(p.dp,d*.24f);
            project(p,(p.water?wd:d)*.5f);
        }
    }
    void correct(F dt){
        for(auto& p:g)if(!p.dead){
            p.v=limited((p.x-p.before)*(1/dt),1580);
            if(!p.water&&p.bed&&fabsf(p.v.y)<50){
                F drag=1/(1+dt*(fabsf(p.v.y)<10?14:6));
                p.v.x*=drag;p.v.z*=drag;
            }
            p.dp=V();
        }
        contacts(pairCount,[&](Band& band){
          for(auto* list:{&band.dry,&band.wet})for(auto pair:*list){
            auto& p=g[pair.i];auto& q=g[pair.j];
            F w=max(0.f,1-norm2(p.x-q.x)*invh2);
            if(w<=0)continue;
            F c=p.water&&q.water?.017f*a.viscosity:(p.water||q.water?.014f:.052f);
            V exchange=(q.v-p.v)*(c*w*w);
            p.dp+=exchange;q.dp-=exchange;
            if(p.water!=q.water&&a.sun>0){
                auto& ice=p.water?q:p;
                ice.T+=dt*w*.021f*a.melt*a.sun;
            }
          }
        });
        for(auto& p:g)if(!p.dead){
            p.v+=limited(p.dp,168);
            if(p.water&&a.drains&&p.x.y>=H-wd*.88f){
                if(p.x.x<1.24f*d){s.west++;p.dead=true;}
                else if(p.x.x>W-1.24f*d){s.east++;p.dead=true;}
            }
        }
        g.erase(remove_if(g.begin(),g.end(),[](const Grain& p){return p.dead;}),g.end());
    }
    void step(F dt){
        t+=dt;s.steps++;
        precipitation(dt);spheres(dt);predict(dt);neighbors();
        for(int k=0;k<a.loops;k++)constraints();
        correct(dt);
    }
    void tank(){
        // Water behind a gate. Snow on the far side of a granite boulder.
        if(!a.noWater)lattice(V(d,H-46,d),V(W*.318f-2*d,46,D-2*d),true);
        F spacing=d*1.01f;
        for(F x=.66f*W;x<W-d;x+=spacing)for(F z=d;z<D-d;z+=spacing){
            F height=2.5f+43*expf(-sq((x-.82f*W)/37)-sq((z-.42f*D)/33))+
                14*expf(-sq((x-.89f*W)/25)-sq((z-.83f*D)/26));
            for(F y=0;y<height;y+=spacing)add({x+signedRand()*.25f,H-y-d*.5f,z+signedRand()*.25f},{});
        }
        spawn({.74f*W,35,D*.52f},{104,640,-45},units(19));
    }
    void stats(){
        s.snow=s.water=s.packed=0;s.balls=int(b.size());s.time=t;s.zmin=D;s.zmax=0;s.energy=0;
        for(auto& p:g){
            if(p.water)s.water++;else s.snow++;
            s.zmin=min(s.zmin,p.x.z);s.zmax=max(s.zmax,p.x.z);
            s.energy+=norm2(p.v);
        }
        for(auto& q:b)s.packed+=q.count;
        s.live=s.water+s.snow+s.packed;
    }
    void run(const Frame& frame,const Ledge* l,int count){
        a=frame;a.loops=clamp(a.loops,1,10);s.press=0;
        if(a.mode==2){
            // A small, repeatable powder bed for trying the desktop controls
            // without waiting for precipitation or the automatic thaw cycle.
            if(!s.steps&&!s.added){
                // Give the brush some real slopes, with a shallow run-up at
                // the left and deeper powder on the far side of the bed.
                for(F x=d;x<W-.5f*d;x+=d)for(F z=.5f*d;z<D;z+=d){
                    F depth=9+2.1f*sinf(x*.062f+z*.04f)+1.4f*cosf(x*.11f-z*.08f)
                            +11*expf(-sq((x-W*.79f+.25f*z)/49))+3*rnd();
                    for(F lift=.5f*d;lift<depth;lift+=d){
                        if(!add({x+d*.12f*signedRand(),H-lift,z+.12f*d*signedRand()},{}))break;
                        g.back().bed=-1;g.back().age=.4f;
                    }
                }
                int seed=units(min(13.f,a.maxRadius));
                spawn({W*.21f,H-14-radius(seed),D*.5f},{},seed);
            }
            if(a.reset&2)spawn({.24f*W,38,D*.5f},{120,0,0},units(12));
            a.sun=(a.reset&4)?1.f:0.f;a.sx=.5f*W;a.sy=H-40;
        }else if(a.mode==1){
            if(!s.steps&&!s.added)tank();
            if((a.reset&2)!=0)spawn({.25f*W,23,D*(.33f+.34f*rnd())},{192,735,signedRand()*97},units(17));
            a.gravity=.43f*frame.gravity;
            a.drains=t>=9.5f;
            a.sun=sat((t-4.4f)*.7f);a.sx=W*(.83f-.065f*(t-5));a.sy=33;
            a.melt*=1.24f;
            if(a.reset&4){a.sun=1;a.melt*=1.5f;a.drains=1;}
            if(!bottle&&t>3.35f){
                spawn({W*.22f,32,D*.57f},{117,660,-38},units(15));bottle=1;
            }
        }
        // Apply after the lab has set its own lighting too. Count discarded
        // water separately so it cannot trigger either of the outlet jets.
        if(a.noSun)a.sun=0;
        if(a.noStorm)a.storm=0;
        if(a.noWater&&s.water){
            auto end=remove_if(g.begin(),g.end(),[](const Grain& p){return p.water;});
            s.removed+=int(g.end()-end);
            g.erase(end,g.end());
        }
        // Resolve the impulse against the old support map. At the reversal
        // some of the leading edge may already be outside the new rectangle.
        if(a.shakeKey>0&&a.shakeSpeed!=0&&!a.mode){
            F speed=clamp(a.shakeSpeed,-855.f,855.f),power=fabsf(speed);
            for(auto& q:b)if(q.bed==a.shakeKey&&q.id!=held&&q.id!=a.grab){
                q.castFrom=q.bed;q.bed=0;q.ground=0;
                if(rolling==q.id){rolling=0;stroke=0;}
                q.v+=V(.88f*speed,-52-.30f*power,0);
                q.omega.z-=.31f*speed/max(1.f,q.r);
            }
            for(auto& p:g)if(!p.water&&!p.dead&&p.bed==a.shakeKey&&rnd()<min(.95f,.17f+power/840)){
                p.castFrom=p.bed;p.bed=0;
                p.v+=V(speed*(.68f+.55f*rnd()),-(45+.31f*power)*(.68f+.77f*rnd()),power*.14f*signedRand());
            }
        }
        setLedges(l,count);
        // A kick belongs to the input sample, never to every solver substep.
        if(a.jolt!=0){
            F kick=clamp(a.jolt,-1.55f,1.55f),power=fabsf(kick);
            for(auto& q:b)if(q.id!=a.grab&&q.id!=held){
                q.v+=V(155*kick,-228*power,0);
                q.ground=0;q.bed=0;
            }
            for(auto& p:g){
                if(!p.water&&p.bed&&rnd()>power*.64f)continue;
                p.v+=V(kick*(82+137*rnd()),-power*(112+200*rnd()),power*signedRand()*72);
                p.bed=0;
            }
        }
        accum+=clamp(a.dt,0.f,.085f);
        constexpr F tick=1.f/100;
        int steps=int((accum+.000001f)/tick);
        // Input can arrive more slowly than the solver. Walk the stroke on
        // each fixed step instead of discarding a large cursor displacement.
        F startX=px,startY=py;
        bool valid=a.x>=0&&a.x<=W&&a.y>=0&&a.y<=H+5;
        if(!valid||px<0||px>W||py<0||py>H+5||
           fabsf(a.x-px)>max(320.f,steps*62.f)||fabsf(a.y-py)>max(45.f,steps*14.f)){
            startX=px=a.x;startY=py=a.y;rolling=0;stroke=0;
        }
        const F endX=a.dragX,endY=a.dragY;
        const bool follow=a.grab&&a.grab==held&&steps>0;
        F fromX=follow?gripX:endX,fromY=follow?gripY:endY;
        handVelocity=follow?limited(V(endX-fromX,endY-fromY,0)*(1/(steps*tick)),1750):V();
        for(int i=1;i<=steps;i++){
            F k=F(i)/steps;
            a.dragX=fromX+(endX-fromX)*k;a.dragY=fromY+(endY-fromY)*k;
            pushControl(startX+(a.x-startX)*k,startY+(a.y-startY)*k,tick);
            step(tick);accum-=tick;
        }
        if(steps>0){gripX=endX;gripY=endY;}
        stats();
    }
#include "Surface3D.inl"
};
#ifdef SNOW_TEST
#include "Verify3D.inl"
#else
#define API extern "C" __declspec(dllexport)
API void* snow_create(F w,F h,F dep,F space){
    try{
        if(!(w>=64&&h>=64&&w<=16384&&h<=16384&&dep>=24&&dep<=200&&space>=2.5f&&space<=8))return nullptr;
        return new Sim(w,h,dep,space);
    }catch(...){return nullptr;}
}
API void snow_destroy(Sim* sim){delete sim;}
API int snow_enter(Sim* sim,const Flight* shot){
    try{return sim&&shot&&sim->arrive(*shot)?1:0;}catch(...){return -1;}
}
API int snow_rebound(Sim* sim,const Flight* shot){
    try{return sim&&shot&&sim->arrive(*shot,true)?1:0;}catch(...){return -1;}
}
API int snow_take(Sim* sim,Flight* shots,int capacity){
    if(!sim||!shots||capacity<int(sim->departures.size()))return -1;
    int n=int(sim->departures.size());
    if(n)memcpy(shots,sim->departures.data(),n*sizeof(Flight));
    sim->departures.clear();return n;
}
API int snow_flight_size(){return sizeof(Flight);}
API int snow_run(Sim* sim,Frame* frame,Ledge* ledges,int count,Face* faces,int cap,Stats* stats){
    try{
        if(!sim||!frame||!stats||count<0||(count&&!ledges)||!faces)return -1;
        sim->run(*frame,ledges,count);*stats=sim->s;
        int n=0;
        for(auto& q:sim->b){
            if(n>=cap)break;
            faces[n++]={q.x.x,q.x.y,q.r,q.v.x,q.v.y,q.x.z,q.v.z,q.id};
        }
        return n;
    }catch(...){return -1;}
}
API int snow_pixels(Sim* sim,uint32_t* out,int width,int height){
    try{
        if(!sim||!out||width<=0||height<=0)return 0;
        sim->render(out,width,height);return 1;
    }catch(...){return 0;}
}
API int snow_abi(){return sizeof(Frame)*1000000+sizeof(Ledge)*10000+sizeof(Stats)*100+sizeof(Face);}
#endif
