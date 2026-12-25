const {chromium}=require(process.env.PLAYWRIGHT_PATH||'playwright');
const assert=require('node:assert/strict');
const path=require('node:path');

(async()=>{
 const browser=await chromium.launch();
 try{
  const page=await browser.newPage({viewport:{width:390,height:844},deviceScaleFactor:2.625,locale:'zh-TW',hasTouch:true,isMobile:true});
  const errors=[];
  page.on('pageerror',e=>errors.push(String(e)));
  await page.route('https://snow.test/**',route=>route.fulfill({path:path.join(__dirname,'../phone/index.html'),contentType:'text/html'}));
  await page.addInitScript(()=>{
   window.requestAnimationFrame=()=>1;
   window.DeviceMotionEvent={requestPermission:async()=>'granted'};
  });
  await page.goto('https://snow.test/');
  const run=s=>page.evaluate(s);
  assert.deepEqual(errors,[]);
  await run("$('lang').click();$('gyro').click()");
  assert.equal(await run("sensing&&$('tilt').textContent"),'Gravity');
  await run('balls=[];spawn(200,300,41);flakes=[];frame(100)');
  for(const [w,h] of [[844,390],[390,844],[320,568],[568,320],[390,844]]){
   await page.setViewportSize({width:w,height:h});
   await run('resize();turnScreen();frame(100)');
   assert.equal(await run('balls[0].r'),41);
   assert.equal(await run('gravityX===0&&calibrating&&screenAngle()%180===(width>height?90:0)'),true);
   assert.equal(await run('Math.abs(ctx.getTransform().a*width/canvas.width-ctx.getTransform().d*height/canvas.height)<1e-6'),true);
   await run('stableAfter=0;sampleMotion({accelerationIncludingGravity:{x:2,y:1,z:9}})');
   assert.equal(await run('measured&&Math.abs(gravityX)<1e-6'),true);
   for(let i=0;i<2;i++){
    const overlaps=await run(`(()=>{
     $('lang').click();
     const buttons=[...document.querySelectorAll("button:not([hidden]),h1,#status")];
     return buttons.filter((b,i)=>{
      const r=b.getBoundingClientRect();
      return r.left<0||r.right>width||buttons.slice(i+1).some(o=>{
       const t=o.getBoundingClientRect();
       return r.left<t.right&&r.right>t.left&&r.top<t.bottom&&r.bottom>t.top
      })
     }).map(b=>b.id||b.tagName)
    })()`);
    assert.deepEqual(overlaps,[],w+'px '+overlaps);
   }
  }
  await run(`stopMotion();balls=[];flakes=[];bank.fill(45);packed.fill(0);
   window.mass=()=>bank.reduce((a,h,i)=>a+(h+packed[i])*cellMass(),0)+dust.reduce((a,p)=>a+p.mass,0)+balls.reduce((a,q)=>a+q.r**3+q.loose*3/(4*PI),0);
   canvas.setPointerCapture=()=>{};
   window.touch=(type,x,y,t)=>{
    const e=new PointerEvent(type,{pointerId:1,clientX:x,clientY:y});
    Object.defineProperty(e,'timeStamp',{value:t});canvas.dispatchEvent(e)
   };
   touch('pointerdown',50,height-45,1);window.base=mass();
   touch('pointermove',160,height-45,41)`);
  assert.equal(await run('grip.x===160&&grip.r>7&&Math.abs(mass()-base)<1e-6'),true);
  await run("touch('pointermove',110,height-90,60);touch('pointerup',84,height-115,71)");
  assert.equal(await run('balls[0].vx<0&&balls[0].vy<0'),true);
  assert.deepEqual(await run('drag=[[5,5,0],[25,25,20],[25,25,130]];flick()'),[0,0]);
  await run(`for(const sign of [-1,1]){
   for(const speed of [150,1200]){
    balls=[];dust=[];live=false;sky=0;
    spawn(sign<0?24:width-24,200,24,sign*speed,10);
    const before=mass();drift(.008);
    if(speed===150&&!(balls.length===1&&balls[0].vx*sign<0))throw Error('gentle wall');
    if(speed===1200&&(balls.length||!dust.length||dust.some(p=>p.vx*sign>=0)))throw Error('wall shatter');
    if(Math.abs(mass()-before)>1e-5)throw Error('wall mass');
   }
   balls=[];dust=[];live=true;side=-sign;seenAt=time;
   spawn(sign<0?24:width-24,200,24,sign*1800,0);drift(.008);
   if(balls.length||dust.length||pending.length!==1)throw Error('transfer priority');
   pending=[];live=false
  }`);
  const pieces=await run(`(async()=>{
   const result=[];
   for(const r of [12,36,98]){
    balls=[];dust=[];bank.fill(0);packed.fill(0);
    const buf=new ArrayBuffer(64),v=new DataView(buf);
    v.setUint8(0,17);v.setInt8(1,1);v.setUint8(3,1);v.setUint32(4,client,true);v.setUint32(8,r,true);
    [.5,r,320,1100,0,0,500].forEach((n,i)=>v.setFloat32(16+i*4,n,true));
    channel={readyState:'open'};wire=async()=>buf;
    await exchange();clearTimeout(timer);channel=null;
    if(balls[0]?.r!==r)throw Error('arrival');
    const expected=r**3+500*3/(4*PI);
    for(let j=0;j<150&&balls.length;j++)drift(.008);
    result.push([r,dust.length,Math.abs(mass()-expected)]);
    for(let j=0;j<300;j++)drift(.008);
    if(dust.length||Math.abs(mass()-expected)>1e-5)throw Error('settled '+mass()+' vs '+expected);
   }
   return result
  })()`);
  console.log('Radius, fragments, volume error',pieces);
  assert.ok(pieces.every(([r,n,d],i)=>d<1e-5&&n>(pieces[i-1]?.[1]||0)));
  assert.deepEqual(await run(`(async()=>{
   const delays=[];
   nextPoll=ms=>delays.push(ms);
   const data=new DataView(new ArrayBuffer(64));
   data.setUint8(0,17);data.setInt8(1,1);data.setUint8(3,1);data.setUint32(4,client,true);
   channel={readyState:'open',close(){}};
   let reply;
   wire=()=>new Promise(resolve=>reply=resolve);
   const inFlight=exchange();
   if(!ship(spawn(40,100,20,-300,-215)))throw Error('send');
   reply(data.buffer);await inFlight;
   return delays
  })()`),[0,0]);
  await page.reload();
  assert.equal(await run('lang'),'en');
  assert.deepEqual(errors,[]);
  console.log('PASS rotation, layout, sensors, language, rolling, flick, PC arrival, fracture and settling');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
