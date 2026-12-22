    // Screen-space surface reconstruction. Opaque and liquid depths are
    // accumulated separately, then bilateral filtering preserves silhouettes.
    struct Pixel { F ice,water,thickness,shade; int kind; };
    vector<Pixel> pixels;
    vector<F> filtered;
    // Splatting records each covered pixel once. Empty desktop regions never
    // need a filter pass. Water can also cover an already shaded snow pixel.
    vector<int> covered,wet;
    int iw=0,ih=0;
    F cs=1,sn=0,ct=1,st=0,scale=1;
    static uint32_t color(F r,F green,F blue,F alpha=1){
        auto byte=[](F k){return uint32_t(clamp(k,0.f,255.f)+.5f);};
        alpha=sat(alpha);
        return (byte(alpha*255)<<24)|(byte(r*alpha)<<16)|(byte(green*alpha)<<8)|byte(blue*alpha);
    }
    V screen(V p)const{
        if(!a.mode)return {p.x*scale,(p.y+(p.z-D*.5f)*.025f)*scale,p.z*scale};
        F x=p.x-W*.5f,y=p.y-H*.74f,z=p.z-D*.5f;
        F ax=cs*x+sn*z,az=-sn*x+cs*z;
        return {iw*.5f+ax*scale,ih*.5f+(ct*y+st*az)*scale,(ct*az-st*y)*scale};
    }
    V local(V n)const{
        F z=n.z*ct+n.y*st;
        return {n.x*cs-z*sn,n.y*ct-n.z*st,n.x*sn+z*cs};
    }
    void line(uint32_t* out,V v0,V v1,uint32_t ink,F width=.5f){
        V p=screen(v0),q=screen(v1);
        int n=max(1,int(max(fabsf(p.x-q.x),fabsf(p.y-q.y))*1.28f));
        for(int j=0;j<=n;j++){
            V v=p+(q-p)*(F(j)/n);
            int x=int(v.x),y=int(v.y);
            if(x>=0&&x<iw&&y>=0&&y<ih){out[x+y*iw]=ink;if(width>1&&y+1<ih)out[x+(y+1)*iw]=ink;}
        }
    }
    void box(uint32_t* out){
        for(int y=0;y<ih;y++)for(int x=0;x<iw;x++){
            F f=max(0.f,1-sq((x-.46f*iw)/(.71f*iw))-sq((y-.54f*ih)/(.73f*ih)));
            out[x+y*iw]=color(9+9*f,16+21*f,30+26*f);
        }
        // Analytic ray / floor intersection and soft contact shadows.
        for(int y=0;y<ih;y++)for(int x=0;x<iw;x++){
            F vx=(x-iw*.5f)/scale,vy=(y-ih*.5f)/scale;
            F vz=(vy-ct*H*.26f)/max(.04f,st);
            F col=vx*cs-vz*sn+W*.5f,z=vx*sn+vz*cs+D*.5f;
            if(col<0||col>W||z<0||z>D)continue;
            F band=(1-z/D)*.42f+.43f;
            F spec=a.sun*expf(-sq((col-a.sx)/65)-sq((z-D*.3f)/65));
            F edge=sat(.12f*min(min(col,W-col),min(z,D-z)));
            F shadow=a.mode==1?expf(-sq((col-W*.555f)/30)-sq((z-D*.52f)/24)):0;
            F val=band*(.83f+.17f*edge)*(1-.68f*shadow);
            out[x+y*iw]=color(15+23*val+33*spec,26+46*val+21*spec,38+52*val+9*spec);
        }
        uint32_t gridInk=color(42,75,94);
        for(int i=1;i<15;i++)line(out,V(W*i/15,H,0),V(W*i/15,H,D),gridInk);
        for(int i=1;i<5;i++)line(out,V(0,H,D*i/5),V(W,H,D*i/5),gridInk);
        for(int k=0;k<2;k++){
            F x=k*W,z=k*D;
            line(out,V(x,H,0),V(x,H,D),color(91,146,168),1.2f);
            line(out,V(0,H,z),V(W,H,z),color(84,139,160));
            for(int j=0;j<2;j++){
                F x2=W*j;
                line(out,V(x,H,z),V(x,H-64,z),color(63,105,126));
                line(out,V(x2,H-64,0),V(x2,H-64,D),color(49,83,103));
            }
        }
        if(a.mode==1&&t<2.1f){
            F x=W*.318f;
            line(out,{x,H,0},{x,H-55,0},color(142,210,224));
            line(out,{x,H,D},{x,H-55,D},color(142,210,224));
            line(out,{x,H-55,0},{x,H-55,D},color(142,210,224));
        }
    }
    void splat(V center,F r,int kind,F shade,const Globe* globe=nullptr){
        V c=screen(center);
        r=max(.7f,r*scale);
        int x0=max(0,int(c.x-r)),x1=min(iw-1,int(c.x+r));
        int y0=max(0,int(c.y-r)),y1=min(ih-1,int(c.y+r));
        for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
            F px=x+.5f-c.x,py=y+.5f-c.y;
            F z2=sq(r)-sq(px)-sq(py);
            if(z2<0)continue;
            F z=sqrtf(z2),depth=c.z+z;
            int index=x+y*iw;
            auto& p=pixels[index];
            if(kind==1){
                if(depth<=p.ice)continue;
                if(p.water<=-1e5f){
                    wet.push_back(index);
                    if(p.ice<=-1e5f)covered.push_back(index);
                }
                p.thickness+=z*1.35f;
                p.water=max(p.water,depth);
            }else if(depth>p.ice){
                if(p.ice<=-1e5f)covered.push_back(index);
                p.ice=depth;p.shade=shade;p.kind=kind;
                if(globe){
                    V n=local(V(px,py,z)*(1/r));
                    F u=dot(n,globe->axis),v=dot(n,globe->up);
                    F patch=v+.16f*sinf(6*u)+.023f*sinf(31*u);
                    p.shade+=.07f*sinf(u*8+v*5)+.035f*cosf(v*19+u*14)-.115f*expf(-sq((patch+.19f)*9));
                }
            }
        }
    }
    void smooth(bool liquid,int pass){
        F cutoff=scale*d*(liquid?1.7f:1.72f);
        const auto& active=liquid?wet:covered;
        for(int k=0;k<pass;k++){
            int jump=a.mode?(k<2?1:2):1;
            int stride=(k%2==0?1:iw)*jump;
            for(int i:active){
                auto& p=pixels[i];F base=liquid?p.water:p.ice;
                int x=i%iw,y=i/iw;
                if(y<2*jump||y>=ih-2*jump||x<2*jump||x>=iw-2*jump){filtered[i]=base;continue;}
                F sum=base*2,wt=2;
                for(int j=-2;j<=2;j++)if(j){
                    Pixel& q=pixels[i+stride*j];
                    F z=liquid?q.water:q.ice;
                    F f=sat(1-sq((z-base)/cutoff))*(abs(j)==1?1.f:.55f);
                    sum+=f*z;wt+=f;
                }
                filtered[i]=sum/wt;
            }
            for(int i:active){
                F& base=liquid?pixels[i].water:pixels[i].ice;
                base=filtered[i];
            }
        }
    }
    V normal(int index,bool water,F depth)const{
        auto delta=[&](int offset){
            auto& p=pixels[index+offset];
            F z=water?p.water:p.ice;
            return fabsf(z-depth)<scale*d*1.65f?z-depth:0.f;
        };
        V n(delta(-1)-delta(1),delta(-iw)-delta(iw),2);
        return n*(1/len(n));
    }
    void render(uint32_t* out,int width,int height){
        iw=width;ih=height;
        if(a.mode){
            cs=cosf(a.turn);sn=sinf(a.turn);st=sinf(a.pitch);ct=cosf(a.pitch);
            F extentZ=.5f*(fabsf(sn)*W+fabsf(cs)*D);
            F extentX=.5f*(fabsf(cs)*W+fabsf(sn)*D);
            F bottomMargin=st*extentZ+ct*H*.26f;
            scale=min(min(.46f*iw/extentX,.46f*ih/max(1.f,bottomMargin)),ih/(H*1.06f));
            box(out);
        }else{
            scale=F(iw)/W;memset(out,0,size_t(iw)*ih*4);
        }
        const Pixel clear{-1e5f,-1e5f,0,0,0};
        if(pixels.size()!=size_t(iw)*ih)pixels.assign(size_t(iw)*ih,clear);
        else for(int k:covered)pixels[k]=clear;
        covered.clear();wet.clear();filtered.resize(pixels.size());
        if(a.mode==1)splat(V(W*.54f,H-5,D*.5f),19,3,.55f);
        for(auto& q:b)splat(q.x,q.r,2,.95f,&q);
        for(auto& p:g)if(!p.water){
            F grain=F((p.id*266991u)%31)*.0011f;
            F shade=.94f+grain-.092f*p.T-.054f*p.pack;
            splat(p.x,d*(p.age<.16f||norm2(p.v)>sq(98.f)?.49f:.865f),0,shade);
        }
        smooth(false,a.mode?8:4);
        bool hasWater=false;
        for(auto& p:g)if(p.water){
            F r=wd*(norm2(p.v)>sq(186.f)?.56f*sqrtf(a.dropSize):.98f);
            splat(p.x,r,1,1);hasWater=true;
        }
        if(hasWater)smooth(true,a.mode?8:4);
        V lightDir(-.39f,-.78f,.487f);
        for(int k:covered){
            int x=k%iw,y=k/iw;
            if(x==0||x>=iw-1||y==0||y>=ih-1)continue;
            auto& p=pixels[k];
            uint32_t base=out[k];
            F noise=F(((x*378551u)^(y*999053u))%103)/103-.5f;
            if(p.ice>-1e5f){
                V n=normal(k,false,p.ice);
                F lambert=sat(dot(n,lightDir)*.63f+.48f);
                F gloss=powf(sat(dot(n,V(-.20f,-.45f,.87f))),18);
                F value=p.shade*(.75f+.305f*lambert)+.038f*gloss+.043f*noise;
                F warm=a.sun*sat(1-fabsf(x/scale-a.sx)/135);
                if(p.kind==3)base=color(12+72*lambert,25+78*lambert,38+85*lambert);
                else base=color(270*value-18+9*warm,244*value+4,190*value+65-14*warm);
            }
            if(p.water>p.ice&&a.alpha>0){
                V n=normal(k,true,p.water);
                F sheen=powf(1-sat(n.z),3);
                F thickness=1-expf(-p.thickness/(d*scale*3.1f));
                F highlight=powf(sat(-.34f*n.x-.46f*n.y+.82f*n.z),48);
                F glow=powf(sat(.29f*n.x-.57f*n.y+.77f*n.z),16);
                F rim=sat(.08f-.8f*n.y);
                F lit=.19f+.58f*rim+.57f*sheen+.91f*highlight+.48f*glow;
                F warm=a.sun*sat(1-fabsf(x/scale-a.sx)/95);
                F spec=lit*(1+.3f*warm);
                F alpha=sat((.32f+.5f*thickness+.31f*sheen+.5f*highlight)*a.alpha);
                F red=min(255.f,10+112*spec+19*warm);
                F green=min(255.f,61+122*lit+10*warm+30*(1-thickness));
                F blue=min(255.f,102+121*lit+31*(1-thickness));
                // Premultiplied over. No screen capture or backdrop sampling.
                F mix=1-alpha;
                auto chan=[&](F c,int shift){return uint32_t(clamp(c*alpha+mix*((base>>shift)&255),0.f,255.f)+.5f)<<shift;};
                base=chan(255,24)|chan(red,16)|chan(green,8)|chan(blue,0);
            }
            out[k]=base;
        }
    }
