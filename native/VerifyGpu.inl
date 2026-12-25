// Included only in Verify3D.exe. Time both renderers on the same immutable
// particle snapshot. Map/readback into the display buffer is part of GPU time.
static void compareDesktopGraphics(bool benchmark) {
    constexpr int width = 914, height = 480;
    Sim sim(1920, 1008, 36, 12);
    Frame f = init();
    f.fast = 1;
    f.loops = 2;
    f.spacing = 12;
    f.depth = 36;
    f.dt = .01f;
    f.dropSize = 1;
    vector<uint32_t> cpu(width*height), hw(cpu.size());
    sim.material.spawn({140,180,18},{180,35,0},sim.material.units(46));
    sim.run(f,nullptr,0);
    sim.present(hw.data(),width,height);
    if (sim.backend != 1) {
        printf("CPU fallback HRESULT %08x (GPU comparisons skipped)\n", unsigned(sim.graphicsError));
        expect(!benchmark && sim.backend == -1 && any_of(hw.begin(), hw.end(),
               [](uint32_t pixel){return pixel != 0;}), "hardware benchmark requires a GPU");
        return;
    }
    printf("D3D11 hardware %ls vendor=%04x device=%04x\n",sim.gpu->adapter.Description,
           sim.gpu->adapter.VendorId,sim.gpu->adapter.DeviceId);
    auto compare = [&](const char* name) {
        sim.run(f,nullptr,0);
        audit(sim);
        const auto before = sim.material.totals;
        auto draw = [&](bool hardware) {
            if (hardware) sim.present(hw.data(),width,height);
            else sim.renderer.render(cpu.data(),width,height);
        };
        draw(false);
        draw(true);
        size_t visible=0, mask=0;
        double error=0;
        for (size_t i=0; i<cpu.size(); ++i) {
            if (cpu[i]) ++visible;
            if (!!cpu[i] != !!hw[i]) ++mask;
            for (int bit=0; bit<32; bit+=8)
                error+=abs(int((cpu[i]>>bit)&255)-int((hw[i]>>bit)&255));
            unsigned alpha=hw[i]>>24;
            expect((hw[i]&255)<=alpha && ((hw[i]>>8)&255)<=alpha &&
                   ((hw[i]>>16)&255)<=alpha, "premultiplied output");
        }
        double mae=error/(4*max(size_t(1),visible));
        printf("%s visible=%zu changed mask=%zu channel MAE=%.5f\n",name,visible,mask,mae);
        expect(visible && mask*1000 <= visible && mae < 1, "hardware pixel parity");
        if (benchmark) {
            vector<double> ms[2];
            for (int i=0;i<40;++i)
                for (int pass=0;pass<2;++pass) {
                    int k=pass^(i&1);
                    auto begin=chrono::steady_clock::now();
                    draw(k!=0);
                    ms[k].push_back(chrono::duration<double,milli>(
                        chrono::steady_clock::now()-begin).count());
                }
            for (int k=0;k<2;++k) {
                sort(ms[k].begin(),ms[k].end());
                printf("  %s median=%.3f p95=%.3f ms\n",k?"GPU":"CPU",
                       (ms[k][19]+ms[k][20])*.5,ms[k][37]);
            }
        }
        expect(sim.backend==1 && !memcmp(&before,&sim.material.totals,sizeof(Stats)),
               "graphics must not advance simulation");
    };
    compare("single ball");
    for (float y=1002;y>766;y-=11.4f)
        for(float x=6;x<1920;x+=11.4f)
            for(float z=6;z<36;z+=12)
                sim.material.add({x,y,z},{});
    for(int i=0;i<16;i++)
        sim.material.spawn({90.f+(i%8)*240,610.f-(i/8)*200,18},{0,1150,0},sim.material.units(77));
    compare("snowbank");
    for(int i=0;i<42;i++)sim.run(f,nullptr,0);
    compare("burst");
    f.sun=.7f; f.sx=770; f.sy=25;
    for(int j=0;j<5000;j++)
        sim.material.add({float(j%100)*10,300.f+j/100*7,27},{},true);
    compare("sun and water");
    f.fast=0;
    compare("quality");
    sim.releaseGraphics();
    expect(!sim.gpu && sim.backend==0,"hibernate releases device");
    sim.present(hw.data(),width,height);
    expect(sim.backend==1,"hardware resume");
    sim.graphicsError=DXGI_ERROR_DEVICE_REMOVED;
    sim.gpu.reset();
    sim.present(hw.data(),width,height);
    expect(sim.backend==-1 && hw==cpu,"CPU fallback on the same physics state");
    puts("PASS D3D11 coverage, colour, hibernation and fallback");
}