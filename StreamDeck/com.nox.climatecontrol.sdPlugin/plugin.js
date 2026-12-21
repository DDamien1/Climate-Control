'use strict';
const fs=require('node:fs');
const path=require('node:path');
const {execFile}=require('node:child_process');
const root=path.join(process.env.LOCALAPPDATA||'', 'ClimateControl');
const file=path.join(root,'StreamDeck','status.json');
const app=path.join(root,'ClimateControl.exe');
const actions=new Set(['toggle','on','off','heat','cool','up','down','fan','dry','auto','temperature','humidity','heatcool','fan-low','fan-medium','fan-high','fan-auto','fan-cycle']);
const commandMap={toggle:'--toggle',on:'--on',off:'--off',heat:'--heat',cool:'--cool',up:'--up',down:'--down',fan:'--fan',dry:'--dry',auto:'--auto',heatcool:'--heatcool','fan-low':'--fan-low','fan-medium':'--fan-medium','fan-high':'--fan-high','fan-auto':'--fan-auto','fan-cycle':'--fan-cycle'};
const labels={on:'ON',off:'OFF',heat:'Chaud',cool:'Froid',up:'+ °',down:'− °',fan:'Ventil.',dry:'Sec',auto:'Auto',heatcool:'Chaud/Froid','fan-low':'Faible','fan-medium':'Moyenne','fan-high':'Forte','fan-auto':'Auto vent.','fan-cycle':'Vitesse'};
function readStatus(){
  try{
    const s=JSON.parse(fs.readFileSync(file,'utf8').replace(/^\uFEFF/,''));
    const age=Date.now()-Date.parse(s.utc);
    if(!Number.isFinite(age)||age< -5000||age>75000)return null;
    return s;
  }catch{return null;}
}
function fmt(n,suffix){return typeof n==='number'&&Number.isFinite(n)?n.toLocaleString('fr-FR',{maximumFractionDigits:1})+suffix:'—';}
function titleFor(key,s){
  if(key==='heatcool')return s&&s.on?(s.mode==='heat'?'Chaud':s.mode==='cool'?'Froid':'Chaud/Froid'):'Chaud/Froid';
  if(key==='fan-cycle'){const names={auto:'Auto',quiet:'Silence',low:'Faible',medium_low:'Moy. basse',medium:'Moyenne',medium_high:'Moy. haute',high:'Forte',turbo:'Turbo'};return s&&s.on?(names[s.fanLevel]||s.fanLevel||'Vitesse'):'Vitesse';}
  if(key==='temperature')return s?fmt(s.temperature,'°C'):'— °C';
  if(key==='humidity')return s?fmt(s.humidity,'%'):'— %';
  if(key==='toggle')return s?(s.on?'ON':'OFF'):'—';
  if(key==='up'||key==='down')return s&&s.on?((key==='up'?'+ ':'− ')+fmt(s.target,'°')):labels[key];
  return labels[key]||'';
}
function run(){
  const args=process.argv.slice(2);
  const arg=(key)=>{const i=args.indexOf(key);return i>=0?args[i+1]:null;};
  const port=arg('-port'),uuid=arg('-pluginUUID'),register=arg('-registerEvent');
  if(!port||!/^[0-9]+$/.test(port)||!uuid||!register)return;
  const ws=new WebSocket('ws://127.0.0.1:'+port);
  const active=new Map(), rendered=new Map();
  let executing=false;
  const send=(event,context,payload)=>{if(ws.readyState===WebSocket.OPEN)ws.send(JSON.stringify({event,context,...(payload?{payload}:{})}));};
  function render(){
    const s=readStatus();
    for(const [context,key] of active){
      const title=titleFor(key,s);
      if(rendered.get(context)!==title){send('setTitle',context,{title,target:0});rendered.set(context,title);}
    }
  }
  ws.addEventListener('open',()=>ws.send(JSON.stringify({event:register,uuid})));
  ws.addEventListener('message',({data})=>{
    let e;try{e=JSON.parse(data);}catch{return;}
    const key=String(e.action||'').split('.').pop();
    if(e.event==='willDisappear'){active.delete(e.context);rendered.delete(e.context);return;}
    if(!actions.has(key)||typeof e.context!=='string')return;
    if(e.event==='willAppear'){active.set(e.context,key);render();}
    if(e.event==='keyDown'&&commandMap[key]){
      if(executing){send('showAlert',e.context);return;}
      executing=true;
      execFile(app,[commandMap[key],'--silent'],{windowsHide:true,timeout:45000},err=>{
        executing=false;send(err?'showAlert':'showOk',e.context);render();
      });
    }
  });
  const interval=setInterval(render,1500);
  ws.addEventListener('close',()=>{clearInterval(interval);process.exit(0);});
  ws.addEventListener('error',()=>{clearInterval(interval);process.exit(1);});
}
if(require.main===module)run();
module.exports={fmt,titleFor,readStatus};
