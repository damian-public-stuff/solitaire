// Optional build tool. The resulting PNG archive is embedded in the Windows EXE.
'use strict';
const path = require('node:path');
const fs = require('node:fs');
const vm = require('node:vm');
const sharp = require('sharp');
const {zipSync} = require('fflate');
const read = name => fs.readFileSync(path.resolve(__dirname, '../..', name),'utf8');
const context = vm.createContext({window:{}, document:{querySelectorAll:()=>[]}});
vm.runInContext(read('cards.js'),context);
vm.runInContext(read('icons.js'),context);
const art = context.window.CardArt;
const files = {};
async function add(name,svg,width,height) {
  const sized = '<svg xmlns="http://www.w3.org/2000/svg" width="'+width+'" height="'+height+'" viewBox="0 0 '+width+' '+height+'">'+
    svg.replace('<svg ', '<svg width="100%" height="100%" ')+'</svg>';
  files[name+'.png'] = new Uint8Array(await sharp(Buffer.from(sized)).png().toBuffer());
}
async function card(name,svg) {
  const rounded = '<svg xmlns="http://www.w3.org/2000/svg" width="240" height="336" viewBox="0 0 100 140"><clipPath id="edge"><rect width="100" height="140" rx="6.5"/></clipPath><g clip-path="url(#edge)">'+svg+'</g></svg>';
  files[name+'.png'] = new Uint8Array(await sharp(Buffer.from(rounded)).png().toBuffer());
}
(async()=>{
  for(const deck of art.decks){
    await card('back-'+deck.id,art.back(deck.id));
    for(const large of [false,true])for(let suit=0;suit<4;suit++)for(let rank=1;rank<=13;rank++){
      if(rank<=10 && deck!==art.decks[0])continue;
      const prefix=(large?'large':'face')+'-'+(rank<=10?'base':deck.id);
      await card(prefix+'-'+rank+'-'+suit,art.face(rank,suit,deck.id,false,large));
    }
  }
  await add('logo',read('spade.svg'),120,130);
  for(let suit=0;suit<4;suit++)await add('suit-'+suit,art.suit(suit).replaceAll('currentColor','#ffffff'),160,125);
  for(const name of vm.runInContext('Object.keys(icons)',context)){
    const svg=context.icon(name).replaceAll('currentColor','#ffffff');
    await add('icon-'+name,svg,72,72);
  }
  fs.writeFileSync(path.resolve(__dirname,'../Art.zip'),zipSync(files,{level:0,mtime:new Date('2022-01-01T12:00:00Z')}));
  console.log(Object.keys(files).length+' embedded card and interface images');
})();
