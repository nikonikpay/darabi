// The 3D part pictures of the design (graphics card, memory, processor, fan), drawn with WebGL from local geometry (no library, no image): drag to turn,
// double-click to stand them back up. A card's picture is an illustration of its kind of part, never a brand or model; the processor's own name is
// written on its metal and the socket picks the Intel or AMD shape. Drawing stops while the page is hidden or off screen, while a benchmark runs and
// with reduced motion (one still frame), and ends by itself when its card leaves the page.
// The memory's module count comes from the inventory once (a drawing of the real number of sticks); a caller that knows it (one stick per lights tab) passes `modules`.
let ramCount
const ramModules = () => ramCount ??= import('./bridge.js').then(m => m.call('inventory.get')).then(i => i?.ramModules || 0).catch(() => 0)
export function model3d(host, kind, { name: partName = '', socket = 'AM4', ram = '', colors = null, modules = 0 } = {}) {
let socket6 = socket, cpuText6 = partName, motionOff6 = matchMedia('(prefers-reduced-motion: reduce)').matches
let ramN = Math.min(4, modules || 2), fit = 1, zoom = 1
const canvas=host.ownerDocument.createElement('canvas')
canvas.style.cssText="width:100%;height:100%;display:block;cursor:grab;touch-action:none"
canvas.setAttribute('aria-label','مدل سه‌بعدی • برای چرخش بکشید')
host.append(canvas)
const gl=canvas.getContext('webgl',{antialias:true,alpha:true,preserveDrawingBuffer:true})
let meta=[0,0,0],data=[],a=-.32,b=.34,spin=0
let dark=0x152332,metal=0x62798c,edge=0x93aebc,black=0x09111b,gold=0xffc64a,cyan=0x4fe3dc
function tri(p,q,r,c,l=1){for(let t of [p,q,r])data.push(...t,(c>>16)/255*l,((c>>8)&255)/255*l,(c&255)/255*l,...meta)}
function quad(p,q,r,s,c,l){tri(p,q,r,c,l);tri(r,s,p,c,l)}
function box(x,y,z,w,h,d,c){
let v=Array.from({length:8},(_,i)=>[x+(i&1?w:-w)/2,y+(i&2?h:-h)/2,z+(i&4?d:-d)/2])
;[[0,1,3,2],[0,2,6,4],[1,3,7,5],[0,1,5,4],[2,3,7,6],[4,5,7,6]].forEach(([p,q,r,s],i)=>quad(v[p],v[q],v[r],v[s],c,[.56,.75,.66,.48,1.3,1][i]))
}

function disc(x,y,z,r,c,hole=0,n=36){
 for(let i=0;i<n;i++){let p=(j,R)=>[x+R*Math.cos(j*6.283/n),y+R*Math.sin(j*6.283/n),z]
 quad(p(i,r),p(i+1,r),p(i+1,hole),p(i,hole),c)}
}
function bolt(x,y,z){disc(x,y,z,.046,black,0,10);disc(x,y,z+.004,.031,edge,0,8);box(x,y,z+.007,.041,.009,.006,black)}
function light(i,n,x,y,z,w,h,d){
 meta=[(i+.5)/n,n,2];box(x,y,z,w,h,d,0xffffff);meta=[0,0,0]
}
function fan(x,y,z,r,dir=1){
 let start=data.length
 disc(x,y,z,r,0x8996a5,r*.956,72);disc(x,y,z+.005,r*.96,0x202530,0,72)
 for(let j=0;j<21;j++) {let xx=(j-10)*.084,hh=Math.sqrt(.88-xx*xx);box(x+r*xx,y,z+.014,.013,2*r*hh,.012,0x57616a)}
 meta=[x,y,dir]
 for(let j=0;j<11;j++){
 let t=j*Math.PI*2/11
 let pt=(s,l)=>{let a=t+.69*s*s+l*(.44-.11*s),R=r*(.19+.735*s);return [x+R*Math.cos(a),y+R*Math.sin(a),z+.04+l*.054+s*.011]}
 for(let k=0;k<8;k++)for(let m=0;m<3;m++)quad(pt(k/8,m/3),pt((k+1)/8,m/3),pt((k+1)/8,(m+1)/3),pt(k/8,(m+1)/3),[0x29323c,0x394550,0x566373][m],.78+k*.035)
 }
 disc(x,y,z+.11,r*.258,edge);disc(x,y,z+.115,r*.24,0x202731)
 for(let i=-1;i<=1;i++)box(x+i*.067,y+i*.025,z+.124,.042,.163,.012,0xb7c9da)
 meta=[0,0,0]
 if(dir===-2)for(let i=start;i<data.length;i+=9){data[i+2]=-data[i+2];if(data[i+8]===-2)data[i+8]=-1}
}
function mesh(){
 if(kind==='gpu'){
 box(0,0,0,5.94,2.01,.77,0x232934)
 for(let i=0;i<105;i++)box(-2.87+i*.055,0,0,.022,2.08,.76,0x85909b)
 for(let side of [-1,1]){
 box(0,0,side*.4,5.96,2.11,.07,0x333e49)
 for(let j of [-1,1]){
 box(0,j*1.04,.42*side,6,.087,.11,edge)
 box(2.94*j,0,.42*side,.12,2.06,.1,metal)
 for(let x of [-2.91,-.97,.97,2.91])bolt(x,j*.935,.49)
 }
 }
 for(let x of [-1.94,0,1.94])fan(x,0,.46,.95,x?1:-1)
 fan(1.94,0,.46,.95,-2)
 for(let j=0;j<23;j++)box(-2.6+j*.15,0,-.46,.055,1.65,.06,0x52606f)
 box(-3.06,0,0,.087,2.39,1.06,0xb5c3cc)
 for(let j=0;j<4;j++)box(-3.115,-.74+j*.48,-.17,.045,.36,.19,black)
 for(let j=0;j<42;j++)if(j!==7)box(-2.57+j*.071,-1.136,-.3,.055,.18,.046,gold)
 box(0,1.07,.26,5.92,.1,.36,dark)
 for(let j=0;j<36;j++)light(j,36,-2.8+j*.16,1.125,.43,.16,.054,.1)
 box(.7,1.09,-.15,.59,.22,.37,black)
 for(let j=0;j<6;j++)box(.48+j*.09,1.206,-.12,.06,.02,.08,metal)
 }else if(kind==='ram'){
 // sticks in slot order: pairs side by side, one gap, then the next pair (A1 A2 _ B1 B2)
 let pos=Array.from({length:ramN},(_,i)=>i+(i>=2?.9:0)),mid=pos[ramN-1]/2
 fit=Math.max(1,(pos[ramN-1]*1.2+1.4)/3.4)
 for(let n=0;n<ramN;n++){
 let k=pos[n]-mid,x=k*.53,y=k*1.2,z=-k*.77
 box(x,y,z,5.45,1.29,.17,black)
 for(let i=0;i<64;i++)if(i!==29)box(x-2.63+i*.0835,y-.658,z,.056,.17,.19,gold)
 for(let side of [-1,1]){
 box(x,y,z+.116*side,5.56,1.07,.09,0x303743)
 box(x,y+.265,z+.17*side,5.55,.47,.04,0x495160)
 for(let i=0;i<32;i++){
 let xx=x-2.64+i*.17
 for(let j=0;j<4;j++){
 let yy=y-.44+j*.22
 tri([xx-.064,yy,z+side*.203],[xx+.064,yy,z+side*.203],[xx,yy+.15,z+side*.203],i%2?dark:black)
 }}
 box(x,y,z+side*.22,1.65,.48,.06,black)
 }
 for(let j=0;j<10;j++)light(j,10,x-2.34+j*.52,y+.603,z,.52,.18,.28)
 for(let j of [-1,1])box(x+j*2.7,y+.52,z,.17,.32,.36,metal)
 label(x,y,z+.256,1.56,.39)
 }
 }else if(kind==='fan'){
 box(0,0,0,2.92,2.92,.5,black);fan(0,0,.27,1.29)
 for(let j=0;j<72;j++){let t=j*Math.PI/36;meta=[j/72,72,2];disc(Math.cos(t)*1.334,Math.sin(t)*1.334,.32,.064,cyan,0,10)}
 meta=[0,0,0];for(let x of [-1.32,1.32])for(let y of [-1.32,1.32])bolt(x,y,.27)
 }else if(kind==='cpu'){
 // four shapes by the processor's own name: Ryzen (AM4 pins / AM5 stepped lid), Core (LGA lid), Core Ultra (LGA with notched lid), Threadripper/EPYC (large)
 let ultra=socket6==='Ultra',tr=socket6==='TR',intel=socket6==='Intel'||ultra,am5=socket6==='AM5',w=tr?3.6:intel?2.33:2.76,h=tr?3.0:2.8
 box(0,0,0,w,h,.115,0x196854)
 for(let i=0;i<26;i++)for(let j=0;j<26;j++)if(i<9||i>16||j<9||j>16)box((i-12.5)*w/28,(j-12.5)*h/28,socket6==='AM4'?-.15:-.07,.055,.055,socket6==='AM4'?.19:.019,gold)
 for(let i=0;i<20;i++)for(let j of [-1,1])box((i-9.5)*w/22,1.29*j,.075,.061,.035,.02,gold)
 if(am5){
 box(0,0,.19,1.98,1.98,.28,0xbec6cb)
 for(let j of [-1,1])for(let q of [-1,0,1]){
 box(q*.79,1.135*j,.19,.38,.32,.28,0xbec6cb)
 box(1.135*j,q*.79,.19,.32,.38,.28,0xbec6cb)
 }
 for(let j of [-1,1])for(let k of [-1,1])for(let i=0;i<3;i++){box(j*(.31+i*.09),k*1.13,.095,.06,.18,.06,black);box(k*1.13,j*(.31+i*.09),.095,.18,.06,.06,black)}
 }else{
 box(0,0,.125,w-.24,h-.31,.15,metal)
 box(0,0,.235,w-.39,h-.46,.14,0xc0c7ca)
 box(0,0,.308,w-.47,h-.54,.015,0xd7dada)
 if(ultra)for(let i of [-1,1])for(let j of [-1,1])box(i*(w/2-.3),j*(h/2-.33),.32,.34,.26,.02,0x9aa3a6)
 if(tr)for(let i of [-1,1])box(i*(w/2-.4),0,.32,.08,h-.9,.02,0x9aa3a6)
 }
 tri([-w/2+.03,-h/2+.04,.1],[-w/2+.23,-h/2+.04,.1],[-w/2+.03,-h/2+.24,.1],gold)
 label(0,0,.344,tr?2.5:1.89,1.78)
 }else{
 box(0,0,0,2.7,3.26,.1,0x18272b)
 for(let j=0;j<27;j++)box(-1.22+j*.09,0,.055,.009,3.14,.005,0x455356)
 box(-.31,.61,.12,1.06,1.12,.15,edge);box(-.31,.61,.21,.9,.95,.05,black)
 for(let j=0;j<20;j++)box(-.7+j*.041,.61,.25,.016,.8,.03,gold)
 for(let i=0;i<4;i++){box(.49+i*.18,.61,.135,.145,1.74,.17,metal);box(.49+i*.18,.61,.23,.06,1.6,.02,black)}
 for(let i=0;i<3;i++){box(-.43,-.44-i*.44,.114,1.55,.142,.16,edge);box(-.43,-.44-i*.44,.2,1.46,.072,.02,black)}
 box(-1.1,.78,.26,.45,1.6,.48,dark)
 for(let j=0;j<22;j++)box(-1.1,.09+j*.066,.5,.4,.027,.059,metal)
 for(let j=0;j<8;j++){box(-.78+j*.127,1.4,.175,.094,.22,.18,metal);disc(.25,-.28-j*.15,.115,.057,edge)}
 box(.84,-.91,.146,.74,.92,.19,dark)
 for(let i=0;i<14;i++){light(i,14,.55+i*.04,-.85,.25,.039,.41,.026);light(i,14,-.88,.18+i*.085,.525,.05,.083,.05)}
 for(let x of [-1.27,1.24])for(let y of [-1.54,1.54])bolt(x,y,.116)
 }
}
function label(x,y,z,w,h){
 function v(i,j){data.push(x+(i-.5)*w,y+(.5-j)*h,z,1,1,1,i,j,3)}
 v(0,0);v(1,0);v(1,1);v(1,1);v(0,1);v(0,0)
}

mesh()
function rebuild(){data=[];mesh();if(gl)gl.bufferData(gl.ARRAY_BUFFER,new Float32Array(data),gl.STATIC_DRAW);draw()}
if(kind==='ram'&&!modules)ramModules().then(n=>{if(n>0&&n!==ramN&&!stopped){ramN=Math.min(4,n);rebuild()}})
let p,tex,lastName='',stopped=false,frame=0,last=0,grab=0,seen=false
let tc=document.createElement('canvas');tc.width=512;tc.height=kind==='ram'?128:512
function refresh(){
 let name=kind==='ram'?(ram||'MEMORY'):cpuText6
 if(name===lastName)return
 lastName=name;let ctx=tc.getContext('2d')
 ctx.fillStyle=kind==='ram'?'#11151d':socket6==='AM5'?'#bec6cb':'#d7dada';ctx.fillRect(0,0,512,512)
 ctx.fillStyle=kind==='ram'?'#e7ebed':'#33393e';ctx.textAlign='center'
 if(kind==='ram'){ctx.font='italic bold 52px Arial';ctx.fillText(name,256,84,480)}
 else{
 ctx.font='bold 40px Arial';const words=String(name).split(/\s+/);let line='',row=0;const rows=[];for(const w of words){if((line+' '+w).trim().length>14&&line){rows.push(line);line=w}else line=(line+' '+w).trim()}rows.push(line);for(const r of rows.slice(0,4))ctx.fillText(r,256,170+(row++)*52,470)
 for(let i=0;i<13;i++)for(let j=0;j<13;j++)if((i*3+j*13+i*j)%7>2)ctx.fillRect(224+i*5,340+j*5,5,5)
 }
 if(gl){gl.bindTexture(gl.TEXTURE_2D,tex);gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,tc);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR)}
}
if(gl){
 p=gl.createProgram()
 for(let [type,src] of [[gl.VERTEX_SHADER,'attribute vec3 v,c,m;uniform vec4 t;uniform float turn;varying vec3 col,tag;void main(){vec3 u=v;if(abs(m.z)==1.){float a=turn*m.z;u.xy=mat2(cos(a),sin(a),-sin(a),cos(a))*(v.xy-m.xy)+m.xy;}float x=u.x*cos(t.x)+u.z*sin(t.x),z=u.z*cos(t.x)-u.x*sin(t.x),y=u.y*cos(t.y)-z*sin(t.y);z=u.y*sin(t.y)+z*cos(t.y);gl_Position=vec4(x*t.z*.51,y*t.w*.51,-z*.12,1.-z*.044);col=c*(.96+.12*sin(x*2.+t.x*4.+y));tag=m;}'],[gl.FRAGMENT_SHADER,'precision mediump float;varying vec3 col,tag;uniform sampler2D decal;uniform sampler2D strip;void main(){vec3 c=col;if(tag.z>2.5)c=texture2D(decal,tag.xy).rgb;else if(tag.z>1.5)c=texture2D(strip,vec2(tag.x,.5)).rgb;gl_FragColor=vec4(c,1.);}']]){
 let sh=gl.createShader(type);gl.shaderSource(sh,src);gl.compileShader(sh);gl.attachShader(p,sh);gl.deleteShader(sh)}
 gl.linkProgram(p);gl.useProgram(p)
 gl.enable(gl.DEPTH_TEST);gl.bindBuffer(gl.ARRAY_BUFFER,gl.createBuffer())
 for(let [j,n] of ['v','c','m'].entries()){let i=gl.getAttribLocation(p,n);gl.enableVertexAttribArray(i);gl.vertexAttribPointer(i,3,gl.FLOAT,false,36,j*12)}
 gl.bufferData(gl.ARRAY_BUFFER,new Float32Array(data),gl.STATIC_DRAW)
 tex=gl.createTexture();gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,gl.createTexture());gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.uniform1i(gl.getUniformLocation(p,'strip'),1);gl.activeTexture(gl.TEXTURE0)
}
let pixels=new Uint8Array(512)
function lights(t){
 const time=t*.0002
 for(let j=0;j<128;j++){
 const q=j/128,own=colors?.(),hex=own?.length?own[Math.min(own.length-1,Math.floor(q*own.length))]:null,c=/^#[0-9a-f]{6}$/i.test(hex||'')?parseInt(hex.slice(1),16):fromHsl(((q*.35+time)%1)*360,1,.57)
 for(let m=0;m<3;m++)pixels[j*4+m]=(c>>(16-8*m))&255
 pixels[j*4+3]=255
 }
}
function fromHsl(h,s,l){const k=n=>(n+h/30)%12,a=s*Math.min(l,1-l),f=n=>l-a*Math.max(-1,Math.min(k(n)-3,Math.min(9-k(n),1)));return Math.round(f(0)*255)<<16|Math.round(f(8)*255)<<8|Math.round(f(4)*255)}
let visible6=true
let watch=new IntersectionObserver(entries=>visible6=entries[0].isIntersecting)
watch.observe(host)
function draw(now=performance.now()){
 let W=canvas.clientWidth*2,H=canvas.clientHeight*2
 if(!W||!H||stopped)return
 if(canvas.width!==W||canvas.height!==H){canvas.width=W;canvas.height=H}
 let scale=Math.min(H/3.92,W/(['gpu','ram'].includes(kind)?6.9:kind==='cpu'&&socket6==='TR'?5:4))/fit*zoom
 let tm=motionOff6?0:now,ang=a+(grab?0:.46*Math.sin(tm*.00052))
 lights(tm);refresh()
 if(gl){
 gl.activeTexture(gl.TEXTURE1);gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,128,1,0,gl.RGBA,gl.UNSIGNED_BYTE,pixels);gl.activeTexture(gl.TEXTURE0)
 gl.viewport(0,0,W,H);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);gl.uniform4f(gl.getUniformLocation(p,'t'),ang,b,scale*3.92/W,scale*3.92/H);gl.uniform1f(gl.getUniformLocation(p,'turn'),tm*.0042);gl.drawArrays(gl.TRIANGLES,0,data.length/9);return}
 let ctx=canvas.getContext('2d'),faces=[]
 ctx.clearRect(0,0,W,H)
 for(let i=0;i<data.length;i+=27){
 let depth=0,points=[0,9,18].map(j=>{let [x,y,z,,,_,cx,cy,r]=data.slice(i+j,i+j+9)
 if(Math.abs(r)===1){let f=tm*.0042*r;[x,y]=[cx+(x-cx)*Math.cos(f)-(y-cy)*Math.sin(f),cy+(x-cx)*Math.sin(f)+(y-cy)*Math.cos(f)]}
 let u=x*Math.cos(ang)+z*Math.sin(ang),v=z*Math.cos(ang)-x*Math.sin(ang);depth+=v*Math.cos(b)+y*Math.sin(b);return [W/2+scale*u,H/2-scale*(y*Math.cos(b)-v*Math.sin(b))]})
 let offset=Math.floor(data[i+6]*128)*4
 faces.push([depth,points,'rgb('+(data[i+8]===2?pixels.slice(offset,offset+3):data.slice(i+3,i+6).map(v=>Math.round(v*255))).join(',')+')',i])}
 for(let [,points,color,i] of faces.sort((x,y)=>x[0]-y[0])){
 if(data[i+8]===3){if(data[i+6]===0){let [o,h,k]=points;ctx.save();ctx.setTransform((h[0]-o[0])/512,(h[1]-o[1])/512,(k[0]-h[0])/tc.height,(k[1]-h[1])/tc.height,...o);ctx.drawImage(tc,0,0);ctx.restore()}continue}
 ctx.beginPath();for(let t of points)ctx.lineTo(...t);ctx.closePath();ctx.fillStyle=ctx.strokeStyle=color;ctx.fill();ctx.stroke()}
}
let drag6=false
canvas.addEventListener('click',e=>{if(drag6)e.stopPropagation()})
canvas.onpointerdown=e=>{drag6=false;grab=1;canvas.setPointerCapture(e.pointerId)}
canvas.onpointermove=e=>{if(canvas.hasPointerCapture(e.pointerId)){if(e.movementX||e.movementY)drag6=true;a+=e.movementX*.014;b=Math.max(-1.5,Math.min(1.5,b+e.movementY*.014));draw()}}
canvas.ondblclick=()=>{a=-.32;b=.34;grab=0;zoom=1;draw()}
// wheel zoom, 100% to 150%; the page keeps scrolling once the limit is reached
canvas.addEventListener('wheel',e=>{let z=Math.max(1,Math.min(1.5,zoom*(e.deltaY<0?1.1:1/1.1)));if(z===zoom)return;e.preventDefault();zoom=z;draw()},{passive:false})
let ro=new ResizeObserver(()=>draw());ro.observe(host)
function tick(t){if(stopped)return;if(host.isConnected)seen=true;else if(seen){stop();return}if(!document.hidden&&visible6&&document.getElementById('app')?.dataset.bench!=='on'&&(!motionOff6||last===0)&&t-last>(gl?(kind==='gpu'||kind==='fan'?34:65):230)&&host.offsetWidth){draw(t);last=t}frame=requestAnimationFrame(tick)}
function stop(){stopped=true;cancelAnimationFrame(frame);ro.disconnect();watch.disconnect();if(gl)gl.getExtension('WEBGL_lose_context')?.loseContext()}
tick(performance.now());host.redraw=()=>{last=0;draw()}
return stop
}
