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
    expect(s.added==s.live+s.west+s.east,"mass loss");
    expect(isfinite(s.energy),"non-finite energy");
    for(auto& q:sim.b)expect(isfinite(q.x.x+q.x.y+q.x.z+q.omega.x+q.v.y),"unstable rotation");
    for(auto& p:sim.g)expect(p.x.z>=0&&p.x.z<=sim.D&&p.x.x>=0&&p.x.x<=sim.W&&p.x.y<=sim.H,"particle escaped");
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
    shelves[1].y+=12;drop.run(f,shelves,2);
    expect(drop.b[0].x.y>264,"window tracking");
    for(int k=0;k<55;k++){drop.run(f,nullptr,0);audit(drop);}
    expect(drop.s.balls==1||drop.s.broken,"shelf removal");
    puts("PASS 3D ledge fall, next ledge, window tracking and removal");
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
int main(){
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
