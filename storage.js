'use strict';
// Windows commits the current hand and any results in a single native transaction.
// On the web the synchronous checkpoint includes a journal until IndexedDB confirms
// the SQLite image. A crash at either boundary can safely replay the same IDs.
const SolitaireStorage = (() => {
  const desktop = location.origin === 'https://solitaire.local' && !!window.chrome?.webview;
  const legacyKey = 'solitaire.session.v1';
  const scope = location.protocol === 'file:' ? location.pathname : new URL('.',location.href).pathname;
  const key = 'solitaire.v2.' + scope;
  const fields = ['id','mode','suits','number','crc','result','endedAt','startedAt','ms','moves','hints','undos','overrides'];
  const schema = `CREATE TABLE IF NOT EXISTS results(
    id TEXT PRIMARY KEY NOT NULL, mode TEXT NOT NULL, suits INTEGER NOT NULL,
    number TEXT NOT NULL, crc TEXT NOT NULL, result TEXT NOT NULL,
    endedAt INTEGER NOT NULL, startedAt INTEGER NOT NULL, ms INTEGER NOT NULL,
    moves INTEGER NOT NULL, hints INTEGER NOT NULL, undos INTEGER NOT NULL,
    overrides INTEGER NOT NULL)`;
  function openArchive() {
    return new Promise((resolve,reject)=>{
      const req=indexedDB.open('solitaire.history',1);
      req.onupgradeneeded=()=>req.result.createObjectStore('archives');
      req.onerror=()=>reject(req.error);
      req.onblocked=()=>reject(Error('The history database is busy.'));
      req.onsuccess=()=>resolve(req.result);
    });
  }
  function access(archive,write) {
    return new Promise((resolve,reject)=>{
      const tx=archive.transaction('archives',write?'readwrite':'readonly');
      const store=tx.objectStore('archives');
      const request=write?store.put(write,scope):store.get(scope);
      tx.oncomplete=()=>resolve(request.result);
      tx.onabort=()=>reject(tx.error || Error('History transaction interrupted.'));
    });
  }
  function merge(db,entries) {
    if(!entries.length)return;
    db.run('BEGIN');
    try {
      for(const entry of entries){
        const row=fields.map(field=>entry[field]);
        const previous=db.exec('SELECT * FROM results WHERE id=?',[entry.id])[0];
        if(previous){
          if(previous.values[0].some((v,i)=>v!==row[i]))throw Error('Conflicting result ID.');
        }else db.run('INSERT INTO results VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?)',row);
      }
      db.run('COMMIT');
    }catch(e){db.run('ROLLBACK');throw e;}
  }
  async function openWeb(onIssue){
    const [SQL,archive]=await Promise.all([initSqlJs(),openArchive()]);
    const bytes=await access(archive);
    const db=new SQL.Database(bytes);
    db.run(schema);
    let current=localStorage.getItem(key);
    const saved=current===null?{snapshot:localStorage.getItem(legacyKey),pending:[]}:JSON.parse(current);
    if(!saved || !Array.isArray(saved.pending) || (saved.snapshot!==null && typeof saved.snapshot!=='string')){
      throw Error('Unreadable checkpoint');
    }
    let {snapshot,pending}=saved, writing=false;
    merge(db,pending);
    const query=db.exec('SELECT * FROM results ORDER BY rowid')[0];
    const events=query?query.values.map(row=>Object.fromEntries(query.columns.map((k,i)=>[k,row[i]]))):[];
    function checkpoint(value,queue){
      if(localStorage.getItem(key)!==current)throw Error('A different tab saved a newer game.');
      const next=JSON.stringify({snapshot:value,pending:queue});
      localStorage.setItem(key,next);
      current=next;
      snapshot=value;
      pending=queue;
    }
    async function flush(){
      if(writing || !pending.length)return;
      writing=true;
      try {
        while(pending.length){
          const count=pending.length;
          merge(db,pending);
          await access(archive,db.export());
          checkpoint(snapshot,pending.slice(count));
        }
      }catch(e){
        onIssue('History update pending. Keep this browser’s site data and reopen the game to retry.');
      }finally{writing=false;}
    }
    void flush();
    return {
      events,
      getItem:()=>snapshot,
      commit(_key,value,entries){
        if(snapshot===value && !entries.length)return;
        checkpoint(value,pending.concat(entries));
        void flush();
      }
    };
  }
  function openDesktop(){
    const vault=window.chrome.webview.hostObjects.sync.vault;
    const saved=JSON.parse(vault.Load());
    if(!saved || !Array.isArray(saved.events))throw Error('Invalid database response');
    return {
      events:saved.events,
      getItem:()=>saved.snapshot,
      commit(_key,value,entries){
        if(saved.snapshot===value && !entries.length)return;
        if(!vault.Commit(value,JSON.stringify(entries)))throw Error('SQLite commit failed.');
        saved.snapshot=value;
      }
    };
  }
  return {desktop,open:onIssue=>desktop?openDesktop():openWeb(onIssue)};
})();
