// Offline comparison of two locally built, trusted DLLs. No desktop input or listener.
#define NOMINMAX
#include <windows.h>
#include "../native/SnowTypes.h"
#include <chrono>
using namespace std;
using namespace snowfall;

struct Engine {
    HMODULE lib;
    void* sim;
    int (*run)(void*, Frame*, Ledge*, int, Face*, int, Stats*);
    int (*draw)(void*, uint32_t*, int, int);
    int (*enter)(void*, Flight*);
    int (*backend)(void*);
    void (*destroy)(void*);
    Face faces[128]{};
    Stats stats{};
    vector<uint32_t> pixels;
    vector<double> times;
    int count = 0;

    explicit Engine(const wchar_t* path, bool hardware) : pixels(914*480) {
        lib = LoadLibraryExW(path, nullptr, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!lib) throw runtime_error("Use absolute paths to RC9 and candidate DLLs");
        auto create = (void*(*)(float,float,float,float))GetProcAddress(lib,"snow_create");
        run = (decltype(run))GetProcAddress(lib,"snow_run");
        draw = (decltype(draw))GetProcAddress(lib,"snow_pixels");
        enter = (decltype(enter))GetProcAddress(lib,"snow_enter");
        destroy = (decltype(destroy))GetProcAddress(lib,"snow_destroy");
        backend = (decltype(backend))GetProcAddress(lib,"snow_backend");
        auto abi = (int(*)())GetProcAddress(lib,"snow_abi");
        if (!create || !run || !draw || !enter || !destroy || bool(backend)!=hardware ||
            !abi || abi()!=sizeof(Frame)*1000000+sizeof(Ledge)*10000+sizeof(Stats)*100+sizeof(Face))
            throw runtime_error("Unexpected version or ABI");
        sim = create(1920,1008,36,12);
        if (!sim) throw runtime_error("scene creation");
    }
    ~Engine() { destroy(sim); FreeLibrary(lib); }
    void batch(int n, float radius, float y, float speed, float gap) {
        for(int i=0;i<n;i++) {
            Flight shot{};
            shot.y=y; shot.r=radius; shot.vx=i%2 ? speed : -speed;
            shot.vy=1300; shot.z=.5f; shot.inset=radius+gap*(i/2);
            if(enter(sim,&shot)!=1) throw runtime_error("transfer rejected");
        }
    }
    void tick(Frame f, bool measure) {
        auto begin=chrono::steady_clock::now();
        count=run(sim,&f,nullptr,0,faces,128,&stats);
        if(count<0 || draw(sim,pixels.data(),914,480)!=1 || (backend && backend(sim)!=1))
            throw runtime_error("solver or hardware rendering failed");
        if(measure) times.push_back(chrono::duration<double,milli>(chrono::steady_clock::now()-begin).count());
    }
    void report() {
        sort(times.begin(), times.end());
        double sum=0;
        for(double t:times) sum+=t;
        printf("%s n=%zu mean=%.3f median=%.3f p95=%.3f ms\n",backend?"GPU":"CPU",times.size(),
               sum/times.size(),times[times.size()/2],times[(times.size()*95+99)/100-1]);
        times.clear();
    }
};
int wmain(int argc,wchar_t** argv) try {
    if(argc!=3) throw runtime_error("CompareGpu <absolute RC9 DLL> <absolute candidate DLL>");
    Engine cpu(argv[1],false),gpu(argv[2],true);
    Frame f{};
    f.spacing=12; f.depth=36; f.dt=.01f;
    f.gravity=f.speed=f.wind=f.viscosity=f.friction=f.strength=f.cohesion=f.dropSize=f.melt=f.heat=1;
    f.loops=2; f.fast=1; f.limit=64; f.maxRadius=43; f.x=f.y=-999; f.alpha=.85f;
    int frames=0;
    auto steps=[&](int n,bool measure){
        for(int i=0;i<n;++i) {
            if(frames++%2) {gpu.tick(f,measure);cpu.tick(f,measure);}
            else {cpu.tick(f,measure);gpu.tick(f,measure);}
            if(cpu.count!=gpu.count || memcmp(&cpu.stats,&gpu.stats,sizeof(Stats)) ||
               memcmp(cpu.faces,gpu.faces,cpu.count*sizeof(Face)))
                throw runtime_error("changed physics trace");
        }
        if(measure) {
            printf("grains=%d water=%d breaks=%d\n",cpu.stats.snow,cpu.stats.water,cpu.stats.broken);
            cpu.report();gpu.report();fflush(stdout);
        }
    };
    steps(5,false);
    for(auto e:{&cpu,&gpu}) e->batch(16,77,.73f,150,107);
    steps(80,true);
    for(auto e:{&cpu,&gpu}) e->batch(10,46,.20f,100,160);
    steps(90,true);
    if(cpu.stats.broken!=26 || cpu.stats.live!=cpu.stats.added)
        throw runtime_error("break / mass regression");
    f.sun=1; f.sx=950; f.sy=720; f.heat=6; f.melt=8;
    steps(60,true);
    if(!cpu.stats.water) throw runtime_error("missing liquid coverage");
    printf("PASS %d identical stats and face snapshots\n",frames);
    return 0;
} catch(const exception& e) {
    fprintf(stderr,"%s\n",e.what());
    return 1;
}
