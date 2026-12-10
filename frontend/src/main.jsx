import React, { useEffect, useMemo, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { QRCodeSVG } from 'qrcode.react';
import { HubConnectionBuilder } from '@microsoft/signalr';
import './style.css';

const API = import.meta.env.VITE_API_URL || 'http://localhost:5080';
const getVoterId = () => {
  let id = localStorage.getItem('melomix_voter_id');
  if (!id) { id = crypto.randomUUID(); localStorage.setItem('melomix_voter_id', id); }
  return id;
};
async function api(path, options = {}) {
  const response = await fetch(`${API}${path}`, options);
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(data.message || `Request failed (${response.status})`);
  return data;
}
function useLiveRefresh(setTick) {
  useEffect(() => {
    const connection = new HubConnectionBuilder().withUrl(`${API}/hubs/votes`).withAutomaticReconnect().build();
    connection.on('ResultsUpdated', () => setTick(x => x + 1));
    connection.on('StateUpdated', () => setTick(x => x + 1));
    connection.start().catch(() => {});
    return () => { connection.stop(); };
  }, [setTick]);
}
function Header() {
  return <header className="hero"><div className="eyebrow">THE AUDIENCE DJ EXPERIENCE</div><h1>MELOMIX <span>2.0</span></h1><h2>YOU CHOOSE THE BEAT!</h2><p>SCAN · VOTE · CONTROL THE MUSIC</p></header>;
}
function Audience() {
  const [songs,setSongs] = useState([]), [state,setState] = useState({isOpen:false}), [selected,setSelected] = useState([]), [message,setMessage] = useState(''), [done,setDone] = useState(false), [tick,setTick] = useState(0);
  useLiveRefresh(setTick);
  useEffect(() => { api('/api/songs').then(setSongs).catch(e=>setMessage(e.message)); api('/api/state').then(setState).catch(()=>{}); }, [tick]);
  const genres = [...new Set(songs.map(s=>s.genre))];
  const toggle = id => setSelected(old => old.includes(id) ? old.filter(x=>x!==id) : old.length<3 ? [...old,id] : old);
  async function submit() {
    setMessage('');
    try {
      const result = await api('/api/votes',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({voterId:getVoterId(),songIds:selected})});
      setDone(true); setMessage(result.message);
    } catch(e) { setMessage(e.message); }
  }
  return <><Header/><main className="wrap">
    <section className="panel intro"><div className={`status ${state.isOpen?'live':''}`}>{state.isOpen?'● VOTING IS LIVE':'● VOTING NOT OPEN YET'}</div><h2>Pick the tracks. Own the night.</h2><p>Choose up to <b>3 songs</b>. The crowd favourites will make it to the MELOMIX DJ set.</p></section>
    {!state.isOpen ? <section className="panel center"><div className="bigicon">🎧</div><h2>Get ready!</h2><p>The voting booth will open soon. Keep this page ready.</p></section> :
    done ? <section className="panel center"><div className="bigicon">🎉</div><h2>Your vote is in!</h2><p>{message}</p><p className="muted">Get ready to hear the crowd's favourites.</p></section> :
    <><div className="selectionbar"><b>Choose your songs</b><span>{selected.length}/3 selected</span></div>
      {genres.map(genre=><section className="genre" key={genre}><h3>{genre}</h3><div className="songgrid">{songs.filter(s=>s.genre===genre).map(song=><button key={song.id} className={`song ${selected.includes(song.id)?'chosen':''}`} onClick={()=>toggle(song.id)}><span className="songcheck">{selected.includes(song.id)?'✓':'＋'}</span><b>{song.title}</b><small>{song.artist}</small></button>)}</div></section>)}
      <button className="primary submit" disabled={!selected.length} onClick={submit}>SUBMIT MY VOTE ↗</button>
    </>}
    {message && !done && <p className="notice">{message}</p>}
    <footer>MELOMIX 2.0 · ONE CROWD. ONE BEAT. ONE NIGHT.</footer>
  </main></>;
}
function Admin() {
  const [key,setKey] = useState(sessionStorage.getItem('melomix_admin_key')||''), [authed,setAuthed] = useState(!!sessionStorage.getItem('melomix_admin_key'));
  const [state,setState] = useState({isOpen:false}), [results,setResults] = useState({songs:[],totalVoters:0}), [songs,setSongs] = useState([]), [minutes,setMinutes] = useState(5), [msg,setMsg] = useState(''), [tick,setTick] = useState(0);
  useLiveRefresh(setTick);
  const publicUrl = `${window.location.origin}/`;
  const headers = {'Content-Type':'application/json','x-admin-key':key};
  async function refresh() { try { const [s,r,all]=await Promise.all([api('/api/state'),api('/api/results'),api('/api/songs')]);setState(s);setResults(r);setSongs(all); } catch(e){setMsg(e.message);} }
  useEffect(()=>{if(authed)refresh();},[authed,tick]);
  async function action(path,body={}) { try { await api(path,{method:'POST',headers,body:JSON.stringify(body)});setMsg('Updated successfully.');refresh(); } catch(e){setMsg(e.message);} }
  function login(e){e.preventDefault();sessionStorage.setItem('melomix_admin_key',key);setAuthed(true);setMsg('');}
  if(!authed) return <><Header/><main className="wrap narrow"><section className="panel"><h2>Admin access</h2><form onSubmit={login}><label>Admin key</label><input type="password" value={key} onChange={e=>setKey(e.target.value)} placeholder="Enter admin key"/><button className="primary">OPEN DASHBOARD</button></form><p className="muted">The admin key is configured in the API appsettings.</p></section></main></>;
  const max = Math.max(1,...results.songs.map(s=>s.votes));
  return <><Header/><main className="wrap">
    <div className="adminhead"><div><div className={`status ${state.isOpen?'live':''}`}>{state.isOpen?'● VOTING LIVE':'● VOTING CLOSED'}</div><h2>Event control room</h2></div><button className="ghost" onClick={()=>{sessionStorage.removeItem('melomix_admin_key');setAuthed(false);}}>Log out</button></div>
    <div className="adminlayout">
      <section className="panel"><h3>Audience QR code</h3><p className="muted">Display this QR on the LED wall. Audience members need internet access.</p><div className="qr"><QRCodeSVG value={publicUrl} size={210} level="H" includeMargin/></div><div className="url">{publicUrl}</div><button className="ghost full" onClick={()=>navigator.clipboard.writeText(publicUrl)}>Copy voting link</button></section>
      <section className="panel"><h3>Voting controls</h3><label>Voting duration</label><select value={minutes} onChange={e=>setMinutes(Number(e.target.value))}><option value={3}>3 minutes</option><option value={5}>5 minutes</option><option value={8}>8 minutes</option><option value={10}>10 minutes</option><option value={0}>No automatic timer</option></select><button className="primary full" onClick={()=>action('/api/admin/start',{minutes:minutes||null})}>▶ OPEN VOTING</button><button className="danger full" onClick={()=>action('/api/admin/stop')}>■ CLOSE VOTING</button><button className="ghost full" onClick={()=>{if(confirm('Delete all votes? This cannot be undone.'))action('/api/admin/reset');}}>Reset all votes</button><p className="muted">Open voting when the MC announces the QR code. Close it before the DJ set.</p></section>
    </div>
    <section className="panel"><div className="stats"><div><strong>{results.totalVoters}</strong><span>Total voters</span></div><div><strong>{results.songs.length}</strong><span>Songs listed</span></div><div><strong>{results.songs.filter(s=>s.votes>0).length}</strong><span>Songs receiving votes</span></div></div><div className="leaderhead"><h3>Live leaderboard</h3><button className="ghost" onClick={refresh}>↻ Refresh</button></div>
      {results.songs.map((s,i)=><div className="resultrow" key={s.id}><div className="resulttop"><b><em>#{i+1}</em> {s.title}</b><span>{s.votes} votes</span></div><div className="track"><div style={{width:`${s.votes/max*100}%`}}/></div><small>{s.artist} · {s.genre}</small></div>)}
    </section>
    <section className="panel"><h3>Song list</h3><p className="muted">Starter songs are preloaded in the database. Additions can be made through the API; see README for extension guidance.</p>{songs.map(s=><span className="chip" key={s.id}>{s.title}</span>)}</section>
    {msg&&<p className="notice">{msg}</p>}<footer>ADMIN CONTROL ROOM · MELOMIX 2.0</footer>
  </main></>;
}
function App(){return window.location.pathname.startsWith('/admin')?<Admin/>:<Audience/>}
createRoot(document.getElementById('root')).render(<App/>);
