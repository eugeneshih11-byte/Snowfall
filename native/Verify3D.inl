#include <chrono>
#include <cstdlib>
static void expect(bool ok,const char* name){
    if(!ok){printf("FAIL %s\n",name);exit(2);}
}
static Frame init(){
    Frame f{};f.dt=.02f;f.gravity=1;f.spacing=5;f.depth=54;f.cohesion=1;f.viscosity=1;
    f.flow=260;f.heat=1;f.melt=1;f.alpha=.85f;f.wind=1;f.limit=64;f.friction=1;f.strength=1;
    f.throwGain=1;f.maxRadius=43;f.loops=3;f.merge=1;f.drains=1;f.speed=1;f.x=f.y=-999;
    return f;
}
static void audit(Sim& sim){
    Stats& s=sim.s;
    expect(s.added==s.live+s.west+s.east+s.exported+s.removed,"mass loss");
    expect(isfinite(s.energy),"non-finite energy");
    for(auto& q:sim.b)expect(isfinite(q.x.x+q.x.y+q.x.z+q.omega.x+q.v.y),"unstable rotation");
    for(auto& p:sim.g)expect(p.x.z>=0&&p.x.z<=sim.D&&p.x.x>=0&&p.x.x<=sim.W&&p.x.y<=sim.H,"particle escaped");
}
static void crossScreens(){
    for(int side:{-1,1}){
        Sim sender(810,410,54,5),receiver(520,254,72,6);
        Frame f=init();f.dt=.01f;f.gate=side;
        auto& q=sender.ball({side>0?790.f:20.f,135,24},{side*804.f,-162,17},sender.units(16));
        q.omega={2,3,8};
        int initial=q.count;F radius=q.r;
        sender.run(f,nullptr,0);audit(sender);
        expect(sender.b.empty()&&sender.departures.size()==1&&sender.s.exported==initial&&!sender.s.broken,"export before wall");
        auto shot=sender.departures.front();
        expect(receiver.arrive(shot),"import");
        auto& received=receiver.b.front();
        expect(received.r==radius&&received.v.x==side*804.f&&received.v.y==shot.vy&&received.v.z==17&&
               received.omega.z==8&&received.x.y==shot.y*receiver.H&&
               ((side>0&&received.x.x<25)||(side<0&&received.x.x>495)),"preserved flight");
        f.gate=-side;receiver.run(f,nullptr,0);audit(receiver);
        expect(receiver.b.size()==1&&receiver.b[0].r==radius&&receiver.departures.empty(),"inbound cannot echo");
        receiver.b[0].v.x=-side*955.f;
        for(int i=0;i<3;i++){receiver.run(f,nullptr,0);audit(receiver);}
        expect(receiver.departures.size()==1&&receiver.departures[0].vx==-side*955.f,"return flight");
        f.gate=side;
        Sim other(810,410,54,5);
        other.ball({side>0?20.f:790.f,135,24},{-side*900.f,-32,0},initial);
        other.run(f,nullptr,0);audit(other);
        expect(other.departures.empty()&&other.s.broken,"opposite side remains solid");
        Sim held(810,410,54,5);
        f.grab=held.ball({side>0?790.f:20.f,135,24},{side*450.f,0,0},initial).id;
        f.dragX=side>0?810.f:0;f.dragY=135;
        held.run(f,nullptr,0);audit(held);
        expect(held.departures.empty(),"held ball cannot travel");
    }
    puts("PASS 3D cross-screen export, return, radius across spacing changes, velocity, spin, wall and grip");
}
static void desktopStrokes(){
    // Both directions on a window and on the desktop. A stationary ball can
    // satisfy a slip check, so require actual travel, spin, growth and coasting.
    for(int dir:{1,-1})for(int mode=0;mode<5;mode++){
        const bool floor=mode==1||mode==4,held=mode==2||mode==4,fast=mode==3;
        Sim w(700,360,54,5);Frame f=init();f.dt=fast?.06f:.02f;
        Ledge e={50,650,206,0,54,50,600,1};
        F bed=floor?360.f:206.f,thickness=mode==1?5.f:10.f;
        w.lattice({86,bed-thickness,1},{528,thickness,50},false);
        for(int i=0;i<9;i++)w.run(f,&e,1);
        F start=dir==1?166.f:530.f;
        int initial=0;
        if(held){
            auto& q=w.ball({start,bed-13,27},{},w.units(13));f.grab=q.id;initial=q.count;
        }
        for(int i=0;i<=(fast?2:40);i++){
            f.x=f.dragX=start+dir*i*(fast?180.f:6.f);f.y=bed-(mode==1?14:4);f.dragY=bed-13;
            w.run(f,&e,1);audit(w);
        }
        expect(w.b.size()==1,"one ball per stroke");
        auto q=w.b[0];
        expect((q.x.x-start)*dir>(fast?45:190)&&q.bed==(floor?-1:1),"supported travel");
        expect(q.count>initial+20&&q.omega.z*dir>5&&q.v.x*dir>180,"growth and rotation");
        expect(fabsf(q.v.x-q.omega.z*q.r)<35,"rolling traction");
        f.grab=0;f.x=f.y=-999;f.dt=.02f;
        for(int i=0;i<7;i++){w.run(f,&e,1);audit(w);}
        expect(w.b.size()==1&&(w.b[0].x.x-q.x.x)*dir>20,"coasting");
    }
    puts("PASS 3D push and held rolling in both directions, thin powder, rapid swipe, spin and coast");
    for(F y:{10.f,18.f,26.f}){
        Sim high(660,360,54,5);Frame u=init();Ledge edge={50,615,y,0,54,50,565,1};
        u.settle=1;
        for(int i=0;i<145;i++)high.run(u,&edge,1);
        u.settle=0;u.y=y-3;
        for(int i=0;i<=46;i++){u.x=115+i*7.f;high.run(u,&edge,1);audit(high);}
        expect(high.b.size()==1&&!high.s.broken&&high.b[0].x.x>385&&high.b[0].bed==1&&
               high.b[0].x.y+high.b[0].r>2,"window at screen top");
    }
    puts("PASS near-top ledges at 10, 18 and 26 pixels retain one rolling ball");
    Sim practice(372,198,54,5);Frame input=init();input.mode=2;input.dt=.03f;
    for(int i=0;i<10;i++)practice.run(input,nullptr,0);
    expect(practice.b.size()==1&&practice.s.snow>500,"practice bed");
    int count=practice.b[0].count;
    for(int i=0;i<26;i++){
        input.x=78+i*7.f;input.y=191;practice.run(input,nullptr,0);audit(practice);
    }
    expect(practice.b.size()==1&&practice.b[0].x.x>217&&practice.b[0].count>count&&
           practice.b[0].omega.z>4,"practice controls");
    puts("PASS 3D practice scene, existing ball rolls and gains snow");
    Sim clean(450,230,54,5);Frame f=init();
    f.y=228;
    for(int i=0;i<20;i++){f.x=70.f+6*i;clean.run(f,nullptr,0);}
    expect(clean.b.empty()&&!clean.s.added,"no snow from empty air");
    clean.lattice({110,225,2},{100,5,40},true);
    for(int i=0;i<20;i++){f.x=70.f+6*i;clean.run(f,nullptr,0);audit(clean);}
    expect(clean.b.empty(),"no rolling water");
    // Previous coverage must be cleared before the next image, for both
    // phases, even if the next image is entirely transparent.
    clean.add({115,178,20},{});
    vector<uint32_t> pixels(450*230);clean.render(pixels.data(),450,230);
    expect(!clean.covered.empty()&&!clean.wet.empty(),"phase coverage");
    clean.g.clear();clean.render(pixels.data(),450,230);
    expect(all_of(pixels.begin(),pixels.end(),[](uint32_t c){return !c;}),"stale pixels");
    puts("PASS no phantom rolling on water or clear desktop, no stale surface pixels");
}
static void mechanics(){
    Frame f=init();f.dt=.02f;
    for(int side:{-1,1})for(int scenario=0;scenario<5;scenario++){
        Sim world(500,320,58,5);
        float speed=scenario==0?86.f:scenario==1?64.f:scenario==4?350.f:955.f;
        auto& ball=world.ball({side<0?23.f:477.f,145,29},{side*speed,scenario==1?810.f:0.f,0},world.units(20));
        if(scenario==3){f.grab=ball.id;f.dragX=side<0?0.f:500.f;f.dragY=145;}
        if(scenario==4)f.strength=.42f;
        for(int k=0;k<5;k++){world.run(f,nullptr,0);audit(world);}
        if((world.s.broken>0)!=(scenario>=2)){printf("wall failed %d %d breaks %d\n",side,scenario,world.s.broken);exit(2);}
        f.grab=0;f.strength=1;
    }
    puts("PASS 3D wall fracture and gentle/glancing, thrown and held, both directions");
    Sim joining(600,500,100,5);
    joining.ball({200,130,51},{90,0,0},joining.units(21));
    joining.ball({241,130,51},{-90,0,0},joining.units(13));
    for(int k=0;k<8;k++){joining.run(f,nullptr,0);audit(joining);}
    expect(joining.s.merged==1&&joining.b.size()==1,"merge");
    Sim depth(600,500,116,5);
    depth.ball({250,130,24},{90,0,0},depth.units(17));
    depth.ball({268,130,96},{-90,0,0},depth.units(17));
    for(int k=0;k<10;k++){depth.run(f,nullptr,0);audit(depth);}
    expect(depth.b.size()==2&&depth.b[0].v.x>0&&depth.b[1].v.x<0,"Z pass");
    puts("PASS same-depth fusion and separate-depth flyby");
    Sim drop(520,420,60,5);
    Ledge shelves[]={{48,246,186,0,60,48,198,1},{224,488,276,0,60,224,264,2}};
    drop.ball({233,165,29},{162,0,0},drop.units(20));
    for(int k=0;k<28;k++){drop.run(f,shelves,2);audit(drop);}
    expect(drop.s.balls==1&&drop.b[0].bed==2&&drop.b[0].ground>0,"ledge cascade");
    F before=drop.b[0].x.y;
    shelves[1].y+=12;drop.run(f,shelves,2);
    expect(!drop.b.empty()&&drop.b[0].x.y<before+3&&drop.b[0].v.y>0&&!drop.b[0].bed,"downward ledge must not pull");
    for(int i=0;i<9;i++)drop.run(f,shelves,2);
    expect(!drop.b.empty()&&drop.b[0].bed==2,"ball catches lowered window");
    for(int k=0;k<55;k++){drop.run(f,nullptr,0);audit(drop);}
    expect(drop.s.balls==1||drop.s.broken,"shelf removal");
    puts("PASS 3D ledge fall, next ledge, separation, recapture and removal");
    Sim held(520,410,60,5);
    auto& q=held.ball({185,205,30},{},held.units(22));f.grab=q.id;
    for(int j=0;j<18;j++){
        f.dragX=185+j*11.f;f.dragY=205-j*6.f;held.run(f,nullptr,0);audit(held);
    }
    f.grab=0;held.run(f,nullptr,0);expect(held.b[0].v.x>350&&held.b[0].v.y<0,"throw");
    for(int k=0;k<55;k++){held.run(f,nullptr,0);audit(held);}
    expect(held.s.broken==1&&held.s.snow>0,"throw fragmentation");
    puts("PASS 3D pickup, release momentum, shatter to real grains");
    Sim over(320,250,54,5);Ledge deck{0,320,110,0,54,0,320,1};
    over.lattice({96,93,4},{60,16,40},true);f.dt=.04f;
    for(int k=0;k<120;k++){over.run(f,&deck,1);audit(over);}
    printf("window water exits %d/%d\n",over.s.west+over.s.east,over.s.added);
    expect(over.s.west+over.s.east>over.s.added*.87f,"3D spill from window");
    Sim heat(520,410,60,5);
    f=init();f.sun=1;f.sx=200;f.sy=88;f.grab=heat.ball({200,88,30},{},heat.units(20)).id;
    f.dragX=200;f.dragY=88;
    for(int k=0;k<45;k++){heat.run(f,nullptr,0);audit(heat);}
    expect(!heat.s.balls&&heat.s.thawed==heat.s.added,"held sun");
    puts("PASS 3D solar melt and release into water");
}
static void movingWindows(){
    for(int fast:{0,1}){
        F d=fast?7.f:5.f,depth=fast?36.f:54.f;
        Sim sim(1080,600,depth,d);
        Frame f=init();f.spacing=d;f.depth=depth;f.loops=fast?2:3;f.fast=fast;
        Ledge rails[]={{40,380,120,0,depth,40,340,1},{20,470,285,0,depth,20,450,2}};
        sim.lattice({64,120-d*.99f,0},{294,d,depth-d*.4f},false);
        for(auto& p:sim.g){p.bed=1;p.age=2;}
        for(int i=0;i<8;i++)sim.run(f,rails,2);
        int total=sim.s.live;
        F start=sim.g[0].x.x;
        rails[0].x0++;rails[0].x1++;rails[0].base++;
        sim.setLedges(rails,2);
        expect(fabsf(sim.g[0].x.x-start-1)<.01,"slow 3D traction");
        rails[0].x0+=535;rails[0].x1+=535;rails[0].base+=535;
        sim.run(f,rails,2);audit(sim);
        for(auto& p:sim.g)expect(p.x.x<390&&p.x.y<130&&p.bed!=1,"3D shelf teleport");
        for(int i=0;i<58;i++){sim.run(f,rails,2);audit(sim);}
        int caught=0;for(auto& p:sim.g)if(p.bed==2&&p.x.y>240&&p.x.y<=285)caught++;
        expect(caught>total*.94f&&sim.s.live==total,"3D lower support and mass");
        F held=sim.g[0].x.x;
        rails[1].span+=250;rails[1].x1+=250;
        sim.setLedges(rails,2);
        expect(fabsf(sim.g[0].x.x-held)<.01,"3D width stretches snow");
    }
    puts("PASS 3D moving shelf, edge loss, lower catch and unchanged mass in both quality modes");
}
static void verifyBands(){
    Sim v(420,212,54,5);
    v.lattice({0,192,0},{420,20,54},false);
    for(int i=0;i<int(v.g.size());i++){
        v.g[i].water=i%3!=0;
        v.g[i].dead=i%57==0;
    }
    for(int pass=0;pass<2;pass++){
        v.neighbors();
        vector<uint64_t> got,expected;
        auto key=[](int i,int j){return (uint64_t(min(i,j))<<32)|max(i,j);};
        for(auto& band:v.bands){
            for(auto* pairs:{&band.dry,&band.wet})for(auto pair:*pairs){
                bool wet=v.g[pair.i].water&&v.g[pair.j].water;
                expect(wet==(pairs==&band.wet),"pair phase");
                got.push_back(key(pair.i,pair.j));
            }
        }
        for(int i=0;i<int(v.g.size());i++)if(!v.g[i].dead)
          for(int j=0;j<i;j++)if(!v.g[j].dead){
            auto& p=v.g[i];auto& q=v.g[j];
            if(norm2(p.x-q.x)<(p.water&&q.water?v.h2:2.04f*v.d*v.d))
                expected.push_back(key(i,j));
          }
        sort(got.begin(),got.end());sort(expected.begin(),expected.end());
        expect(got==expected&&v.pairCount==got.size(),"missing or duplicate neighbours");
        for(auto& p:v.g){p.x.y-=48.f;p.x.x=min(v.W,p.x.x+v.signedRand()*3);}
    }
    puts("PASS parallel bands exactly match brute force before and after moving mixed particles");
    Frame f=init();f.spacing=7;f.depth=36;f.fast=1;f.loops=2;f.dt=.03f;f.settle=1;
    Sim normal(800,430,36,7);
    Ledge shelf{20,708,202,0,36,20,688,1};
    vector<uint32_t> image(640*344);
    for(int i=0;i<215;i++)normal.run(f,&shelf,1);
    int before=normal.s.live;
    f.settle=0;
    for(int i=0;i<35;i++){
        f.x=102+9.f*i;f.y=198;
        normal.run(f,&shelf,1);audit(normal);
        normal.render(image.data(),640,344);
    }
    expect(normal.s.live==before&&normal.s.balls==1&&normal.b[0].x.x>285,"smooth mode swipe and mass");
    expect(!normal.covered.empty(),"smooth image");
    puts("PASS smooth 3D desktop roll, 80 percent raster and mass conservation");
}
static void weatherSwitches(){
    for(int fast:{0,1}){
        Frame f=init();f.fast=fast;f.dt=.02f;
        Sim desk(480,300,54,5);
        desk.add({200,130,25},{},true);
        desk.add({241,120,25},{});
        f.grab=desk.ball({140,92,27},{},desk.units(16)).id;
        f.dragX=f.sx=140;f.dragY=f.sy=92;f.sun=1;f.storm=1;f.noSun=1;f.noStorm=1;
        desk.run(f,nullptr,0);audit(desk);
        expect(desk.a.sun==0&&desk.a.storm==0&&desk.s.water==1&&!desk.s.thawed,"weather disabled");
        int packed=desk.s.packed;
        f.noWater=1;f.dt=0;
        desk.run(f,nullptr,0);audit(desk);
        expect(desk.s.packed==packed&&desk.s.snow==1&&desk.s.water==0&&desk.s.removed==1,"clear water only");
        f.noSun=0;f.dt=.04f;
        for(int i=0;i<280;i++){
            desk.run(f,nullptr,0);audit(desk);
            expect(!desk.s.water&&!desk.s.west&&!desk.s.east,"dry thaw created water");
        }
        expect(desk.s.removed==desk.s.added&&desk.s.thawed==packed+1,"dry grain and ball thaw");
        f.noWater=0;f.grab=0;
        desk.add({140,92,27},{});desk.g.back().T=.9999f;
        desk.run(f,nullptr,0);audit(desk);
        expect(desk.s.water==1,"new water only");
        Sim lab(372,198,116,5);
        f.mode=1;f.noSun=f.noWater=1;f.reset=4;
        lab.run(f,nullptr,0);audit(lab);
        expect(lab.s.snow>0&&!lab.s.water&&!lab.a.sun,"lab overrides");
    }
    puts("PASS 3D independent sun, storm and water, dry thaw, re-enable and laboratory");
}
static void earlyThaw(){
    for(bool right:{false,true}){
        Sim desk(980,510,54,5);
        auto f=init();f.sun=.05f;f.lowSun=1;f.dt=.01f;
        f.sx=right?900.f:80.f;f.sy=498;f.noWater=1;
        for(int j=0;j<6;j++)for(F x:{80.f,900.f})desk.add({x,507.5f,8+j*6.f},{});
        for(int i=0;i<44;i++){desk.run(f,nullptr,0);audit(desk);}
        expect(desk.g.size()==6&&desk.s.thawed==6,"horizon thaw");
        for(auto& p:desk.g)expect(fabsf(f.sx-p.x.x)>680,"far side preserved");
    }
    puts("PASS rising sun thaws near side first at low altitude, both directions");
}
static void flingWindow(){
    for(int sign:{-1,1}){
        Sim v(950,480,54,5);
        auto f=init();f.dt=.01f;f.strength=5;
        Ledge l[]={{10,930,150,0,54,10,920,7},{10,930,346,0,54,10,920,8}};
        v.setLedges(l,2);
        auto& one=v.ball({460,135,27},{},v.units(15));one.bed=7;one.ground=1;
        auto& two=v.ball({700,331,27},{},v.units(15));two.bed=8;two.ground=1;
        for(int i=0;i<20;i++){v.add({180.f+i*6,147.5f,23},{});v.g.back().bed=7;}
        v.add({745,343.5f,21},{});v.g.back().bed=8;
        f.shakeKey=7;f.shakeSpeed=sign*330.f;
        v.run(f,l,2);audit(v);
        expect(v.b[0].v.x*sign>250&&v.b[0].v.y< -110&&v.b[0].castFrom==7,"fling direction");
        expect(fabsf(v.b[1].v.x)<1&&v.b[1].bed==8&&v.g.back().bed==8,"fling other ledge");
        expect(any_of(v.g.begin(),v.g.end(),[](const Grain& p){return p.castFrom==7&&p.v.y< -45;}),"fling powder");
        f.shakeKey=0;f.shakeSpeed=0;
        bool landed=false;
        for(int i=0;i<96;i++){
            v.run(f,l,2);audit(v);
            expect(v.b.size()==2&&v.b[0].bed!=7,"fling recapture");
            if(v.b[0].bed==8){landed=true;break;}
        }
        expect(landed&&v.g.size()==21,"fling catch");
    }
    puts("PASS 3D window shake: isolated ledge, both directions, powder, lower catch and mass");
}
static void motionInput(){
    for(int sign:{-1,1}){
        Sim desk(700,350,54,5);
        auto f=init();f.side=.52f*sign;f.gravity=.854f;
        desk.ball({350,332,27},{},desk.units(17));
        for(int i=0;i<25;i++){desk.run(f,nullptr,0);audit(desk);}
        expect(desk.b.size()==1&&sign*(desk.b[0].x.x-350)>22,"inclined ground");
        desk.add({160,345,15},{},true);desk.add({232,345,35},{});
        f.side=0;f.gravity=1;f.jolt=F(sign);f.dt=.01f;
        desk.run(f,nullptr,0);audit(desk);
        expect(desk.b[0].v.y<-190&&desk.g[0].v.y<-60&&desk.g[1].v.y<-60,"jolt");
        auto vy=desk.b[0].v.y;
        f.jolt=0;desk.run(f,nullptr,0);audit(desk);
        expect(desk.b[0].v.y>vy,"no repeated jolt");
        Sim held(500,300,54,5);
        f.grab=held.ball({200,112,26},{},held.units(14)).id;
        f.dragX=200;f.dragY=112;f.jolt=F(sign);
        held.run(f,nullptr,0);audit(held);
        expect(held.b[0].v.y>-20&&fabsf(held.b[0].v.x)<10,"held grip");
    }
    puts("PASS 3D gravity left and right, single jolt, grip, ice and liquid displacement");
}
static void followHand(){
    for(int mode=0;mode<4;mode++)for(int step:{2,4,6}){
        bool grip=mode&1,fast=mode<2;
        Frame f=init();f.dt=.01f*step;
        if(fast){f.fast=1;f.depth=36;f.spacing=7;f.loops=2;}
        Sim s(1080,432,f.depth,f.spacing);
        Ledge shelf={50,1040,285,0,f.depth,50,990,1};
        s.lattice({130,272,1},{764,13,f.depth-4},false);
        for(int i=0;i<8;i++)s.run(f,&shelf,1);
        if(grip)f.grab=s.ball({175,270,f.depth*.5f},{},s.units(15)).id;
        F mean=0,peak=0,finish=0;
        for(int i=0;i<=144/step;i++){
            F time=step*i*.01f;
            f.x=f.dragX=time<.6f?175+860*time:time<1.2f?691-710*(time-.6f):265;
            f.y=281;f.dragY=270;
            s.run(f,&shelf,1);audit(s);
            if(!i)continue;
            expect(s.b.size()==1,"hand contact dropped or duplicated");
            finish=fabsf(s.b[0].x.x-f.x);peak=max(peak,finish);mean+=finish;
            if(step*i==66)expect(s.b[0].v.x<-550,"late hand reversal");
        }
        mean/=144/step;
        expect(mean<2&&peak<22&&finish<1&&fabsf(s.b[0].v.x)<4,"3D hand tracking and braking");
        printf("hand fast %d held %d frame %dms mean %.2f peak %.2f stop %.2f\n",int(fast),int(grip),10*step,mean,peak,finish);
    }
    puts("PASS 3D follow, reverse and stop, 2 quality modes, rolling and held, 20/40/60 ms");
}
static void capacity(){
    Flight trial{};
    trial.y=.5f;trial.z=.5f;trial.vx=80;trial.r=10;
    Sim full(800,440,54,5);
    for(int i=0;i<Sim::BallLimit;i++)expect(full.arrive(trial),"arrival under cap");
    const int mass=full.s.added;
    expect(!full.arrive(trial)&&!full.spawn({},{},10)&&full.s.added==mass,"ball capacity");
    full.stats();audit(full);
    Sim high(800,440,54,5);
    trial.r=98;
    expect(!high.arrive(trial)&&!high.s.added&&high.b.empty(),"single oversized transfer");
    trial.r=70;
    for(int i=0;i<3;i++)expect(high.arrive(trial),"multiple same-frame arrivals");
    expect(!high.arrive(trial)&&high.b.size()==3,"packed parcel budget");
    int packed=high.s.added;
    for(auto& q:high.b) high.breakBall(q,{0,-1,0},300);
    high.b.clear();
    expect(int(high.g.size())==packed,"burst respects reserved budget");
    while(high.room(1))high.add({100,100,10},{});
    expect(!high.add({},{})&&high.g.size()==Sim::ParcelLimit,"natural snow cap");
    high.stats();audit(high);
    high.g.pop_back();high.s.west++;
    trial.r=1;
    expect(high.arrive(trial),"capacity recovered after runoff");
    high.stats();audit(high);
    Sim invalid(800,440,54,5);
    trial.loose=numeric_limits<F>::quiet_NaN();
    expect(!invalid.arrive(trial),"invalid loose snow");
    trial.loose=0;trial.vx=2;
    expect(!invalid.arrive(trial)&&invalid.arrive(trial,true),"low speed only for internal bounce");
    puts("PASS 3D shared ball and parcel limits, rejection, shatter reservation and recovery");
}
int main(){
    capacity();
    followHand();
    motionInput();
    earlyThaw();flingWindow();
    weatherSwitches();
    movingWindows();
    verifyBands();
    crossScreens();
    desktopStrokes();
    mechanics();
    Frame f=init();
    Sim field(640,380,54,5);
    Ledge ledge{76,540,260,0,54,76,464,1};
    f.settle=1;
    for(int i=0;i<510;i++){field.run(f,&ledge,1);audit(field);}
    printf("10s precipitation: %d snow\n",field.s.snow);
    f.settle=0;
    for(int i=0;i<60;i++){f.x=95+5.f*i;f.y=258;field.run(f,&ledge,1);audit(field);}
    printf("rolling: %d spheres, %d packed grains\n",field.s.balls,field.s.packed);
    for(auto& q:field.b)printf("ball x %.1f y %.1f r %.1f v %.1f w %.1f\n",q.x.x,q.x.y,q.r,q.v.x,q.omega.z);
    expect(field.s.balls==1&&field.s.packed>20,"rolling pickup");
    auto& roll=field.b[0];
    expect(roll.x.x>300&&roll.v.x>150&&roll.omega.z>5,"real snowfall motion");
    expect(fabsf(roll.v.x-roll.omega.z*roll.r)<32,"rolling slip");
    puts("PASS 3D rolling and mass exchange");
    f=init();f.mode=1;f.dt=.04f;
    Sim tank(372,198,116,5);
    int front=0,back=0;float maxPressure=0;
    auto start=chrono::steady_clock::now();
    for(int i=0;i<385;i++){
        tank.run(f,nullptr,0);audit(tank);
        if(i%25==0){
            printf("t=%4.1f live %d water %d ice %d packed %d broken %d melt %d out %d/%d maxPressure %.3f\n",tank.t,tank.s.live,tank.s.water,tank.s.snow,tank.s.packed,tank.s.broken,tank.s.thawed,tank.s.west,tank.s.east,tank.s.press);
            fflush(stdout);
        }
        if(i>=55&&i<102)for(auto& p:tank.g)if(p.water&&p.x.x>tank.W*.54f){
            if(p.x.z>tank.D*.73f)front++;
            if(p.x.z<tank.D*.27f)back++;
        }
        maxPressure=max(maxPressure,tank.s.press);
    }
    printf("both channels %d %d, pressure peak %.3f, elapsed %.1fs\n",front,back,maxPressure,chrono::duration<double>(chrono::steady_clock::now()-start).count());
    expect(front>0&&back>0&&maxPressure>.01f&&tank.s.broken&&tank.s.thawed>=2100&&tank.s.live==0,"tank cycle");
    puts("PASS 3D pressure, bypass on Z, two-phase conservation, both outlets");
    return 0;
}
