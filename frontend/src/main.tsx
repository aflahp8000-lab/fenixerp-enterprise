import React, { useEffect, useMemo, useState } from 'react';
import { createRoot } from 'react-dom/client';
import './style.css';
import Business from './Business';

type Tenant = { id: string; name: string; code: string; isActive: boolean; createdAt: string };
type Session = { token: string; fullName: string; email: string; expiresAt: string };
type AuthMode = 'login' | 'signup';

async function request<T>(path: string, method = 'GET', payload?: unknown, token?: string): Promise<T> {
  const headers: Record<string, string> = { 'Content-Type': 'application/json' };
  if (token) headers.Authorization = 'Bearer ' + token;
  const res = await fetch(path, {
    method, headers, body: payload === undefined ? undefined : JSON.stringify(payload),
  });
  if (!res.ok) {
    const error = await res.json().catch(() => null);
    throw new Error(error?.error || error?.title || 'Request failed (' + res.status + ')');
  }
  return (res.status === 204 ? null : await res.json()) as T;
}

function App() {
  const adminPortal = window.location.pathname.startsWith('/admin');
  const [session, setSession] = useState<Session | null>(() => {
    try {
      const previous = sessionStorage.getItem('fenixerp-session');
      if (!previous) return null;
      const value = JSON.parse(previous) as Session;
      return new Date(value.expiresAt).getTime() > Date.now() ? value : null;
    } catch { return null; }
  });
  const [adminSecret,setAdminSecret]=useState('');
  const [overview,setOverview]=useState<{users:number;tenants:number;records:number}|null>(null);
  const [page, setPage] = useState('tenants');
  const [mode, setMode] = useState<AuthMode>('login');
  const [fullName, setFullName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [tenants, setTenants] = useState<Tenant[]>([]);
  const [name, setName] = useState('');
  const [code, setCode] = useState('');
  const [active, setActive] = useState(true);
  const [editing, setEditing] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);

  const visible = useMemo(() => tenants.filter(t =>
    (t.name + ' ' + t.code).toLowerCase().includes(search.toLowerCase())), [tenants, search]);

  async function load(token = session?.token) {
    if (!token) return;
    setTenants(await request<Tenant[]>('/api/tenants/?take=100', 'GET', undefined, token));
  }

  useEffect(() => {
    if (session) {
      void load(session.token).catch(e => setError(String(e)));
    } else setTenants([]);
  }, [session?.token]);

  async function perform(action: () => Promise<void>) {
    setError(''); setNotice(''); setBusy(true);
    try { await action(); }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); }
  }

  function logout() {
    sessionStorage.removeItem('fenixerp-session');
    setOverview(null); setAdminSecret(''); setSession(null); setEditing(null); setPassword(''); setError(''); setNotice('');
  }

  async function authenticate(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    await perform(async () => {
      const signup = !adminPortal && mode === 'signup';
      const answer = await request<Session>(signup ? '/api/auth/register' : '/api/auth/login',
        'POST', signup ? { fullName, email, password } : { email, password });
      sessionStorage.setItem('fenixerp-session', JSON.stringify(answer));
      setSession(answer);
      setPassword('');
      setNotice('Signed in successfully.');
    });
  }

  function beginEdit(tenant: Tenant) {
    setEditing(tenant.id); setName(tenant.name); setCode(tenant.code);
    setActive(tenant.isActive); window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  function resetForm() {
    setEditing(null); setName(''); setCode(''); setActive(true);
  }

  async function saveTenant(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    await perform(async () => {
      await request('/api/tenants/' + (editing || ''), editing ? 'PUT' : 'POST',
        { name, code, isActive: active }, session!.token);
      setNotice(editing ? 'Tenant updated successfully.' : 'Tenant created successfully.');
      resetForm();
      await load();
    });
  }

  async function removeTenant(tenant: Tenant) {
    if (!window.confirm('Delete ' + tenant.name + '? This cannot be undone.')) return;
    await perform(async () => {
      await request('/api/tenants/' + tenant.id, 'DELETE', undefined, session!.token);
      if (editing === tenant.id) resetForm();
      setNotice('Tenant deleted successfully.');
      await load();
    });
  }

  if (!session) return (
    <div className="auth-page">
      <div className="brand-panel">
        <div className="brand-icon">F</div>
        <div className="eyebrow">MULTI-TENANT ERP PLATFORM</div>
        <h1>Run your operations with clarity.</h1>
        <p>One organized workspace to manage your business tenants and account access.</p>
        <div className="panel-footer">FenixERP · Enterprise demo</div>
      </div>
      <div className="auth-side">
        <section className="auth-card">
          <div className="small-logo"><span>F</span> FenixERP</div>
          <h2>{adminPortal ? 'Administrator sign in' : mode === 'signup' ? 'Create your account' : 'Welcome back'}</h2>
          <p className="muted">{mode === 'signup' ? 'Get started with your own tenant workspace.' : 'Sign in to manage your tenant workspace.'}</p>
          {error && <p className="alert" role="alert">{error}</p>}
          <form onSubmit={authenticate} className="stack">
            {mode === 'signup' && <label>Full name<input type="text" required minLength={2} maxLength={100}
              autoComplete="name" value={fullName} onChange={e => setFullName(e.target.value)} placeholder="Your full name" /></label>}
            <label>Email address<input type="email" required autoComplete="email" value={email}
              onChange={e => setEmail(e.target.value)} placeholder="you@example.com" /></label>
            <label>Password<input type="password" required minLength={mode === 'signup' ? 10 : 1}
              autoComplete={mode === 'signup' ? 'new-password' : 'current-password'}
              value={password} onChange={e => setPassword(e.target.value)}
              placeholder={mode === 'signup' ? 'At least 10 characters' : 'Enter your password'} /></label>
            <button type="submit" className="primary full" disabled={busy}>{busy ? 'Please wait...' : mode === 'signup' ? 'Create account' : 'Sign in'}</button>
          </form>
          {!adminPortal && <div className="switch">{mode === 'login' ? 'New to FenixERP?' : 'Already have an account?'}{' '}
            <button className="text-button" onClick={() => { setMode(mode === 'login' ? 'signup' : 'login'); setError(''); }}>
              {mode === 'login' ? 'Create an account' : 'Sign in'}
            </button>
          </div>}
          <p><a href={adminPortal?"/user":"/admin"}>{adminPortal?"User portal":"Admin portal"}</a></p>
          <p className="fineprint">Portfolio demo · Do not store sensitive business data.</p>
        </section>
      </div>
    </div>
  );

  if(adminPortal) return <div className="page"><header className="topbar"><strong>FenixERP | Platform administration</strong><button className="outline" onClick={logout}>Sign out</button></header><main className="workspace"><h1>Admin dashboard</h1><p><a href="/user">Open user portal</a></p>{error&&<p className="alert">{error}</p>}<section className="panel"><form className="stack" onSubmit={e=>{e.preventDefault();void perform(async()=>{setOverview(null);const res=await fetch('/api/admin/overview',{headers:{Authorization:'Bearer '+session.token,'X-Admin-Secret':adminSecret}});if(!res.ok)throw new Error('Administrator access denied or not configured.');setOverview(await res.json());setAdminSecret('')})}}><label>Administrator access secret<input type="password" required value={adminSecret} onChange={e=>setAdminSecret(e.target.value)}/></label><button className="primary" disabled={busy}>Load platform overview</button></form></section>{overview&&<div className="stats">{Object.entries(overview).map(([k,v])=><div className="stat" key={k}><span>{k}</span><strong>{v}</strong></div>)}</div>}</main></div>;
  return (
    <div className="app-shell">
      <aside className="sidebar">
        <div className="sidebar-brand"><span className="brand-icon compact">F</span><strong>FenixERP</strong></div>
        <div className="sidebar-heading">WORKSPACE</div>
        <button className={'nav-item '+(page==='tenants'?'selected':'')} style={{width:'100%',textAlign:'left',border:0,cursor:'pointer',color:'inherit',background:page==='tenants'?'#293959':'transparent'}} onClick={()=>setPage('tenants')}>▦ &nbsp; Tenant Management</button><div className="sidebar-heading">BUSINESS MASTERS</div>{["companies","branches","categories","products","customers","suppliers","warehouses","units","payment-methods","tax-categories"].map(k=><button key={k} className={'nav-item '+(page===k?'selected':'')} style={{width:'100%',textAlign:'left',border:0,cursor:'pointer',color:'inherit',background:page===k?'#293959':'transparent'}} onClick={()=>setPage(k)}>{k.replace(/-/g,' ').replace(/^./,c=>c.toUpperCase())}</button>)}
        <div className="sidebar-bottom"><div className="avatar">{session.fullName.slice(0, 1).toUpperCase()}</div>
          <div className="account"><strong>{session.fullName}</strong><small>{session.email}</small></div></div>
      </aside>
      <div className="page">
        <header className="topbar">
          <span className="breadcrumb">Workspace <span>/</span> {page}</span>
          <a href="/admin">Admin portal</a><button className="outline" onClick={logout}>Sign out</button>
        </header>
        <main className="workspace">
          {page==='tenants' ? <><div className="heading"><div><div className="eyebrow dark">TENANT ADMINISTRATION</div>
            <h1>Manage tenants</h1><p className="muted">Create and organize the businesses associated with your account.</p></div></div>
          {error && <p className="alert" role="alert">{error}</p>}
          {notice && <p className="success" role="status">{notice}</p>}
          <div className="stats">
            <div className="stat"><span>Total tenants</span><strong>{tenants.length}</strong><small>In your workspace</small></div>
            <div className="stat"><span>Active tenants</span><strong>{tenants.filter(t => t.isActive).length}</strong><small>Currently enabled</small></div>
            <div className="stat"><span>Inactive tenants</span><strong>{tenants.filter(t => !t.isActive).length}</strong><small>Currently disabled</small></div>
          </div>
          <section className="panel">
            <div className="panel-title"><div><h2>{editing ? 'Edit tenant' : 'Create a tenant'}</h2>
              <p className="muted">Tenant codes must be unique within your account.</p></div>
              {editing && <button className="outline" type="button" onClick={resetForm}>Cancel editing</button>}</div>
            <form className="tenant-form" onSubmit={saveTenant}>
              <label>Tenant name<input required maxLength={120} value={name} placeholder="e.g. Acme Retail"
                onChange={e => setName(e.target.value)} /></label>
              <label>Tenant code<input required minLength={2} maxLength={40}
                pattern="[A-Za-z0-9_-]+" value={code} placeholder="e.g. ACME001"
                onChange={e => setCode(e.target.value.toUpperCase())} /></label>
              <label className="checklabel"><input type="checkbox" checked={active} onChange={e => setActive(e.target.checked)} />Active</label>
              <button className="primary" disabled={busy} type="submit">{busy ? 'Saving...' : editing ? 'Save changes' : '+ Create tenant'}</button>
            </form>
          </section>
          <section className="panel">
            <div className="panel-title"><div><h2>All tenants</h2><p className="muted">Your tenant records are private to this account.</p></div>
              <button className="outline" type="button" onClick={() => { void perform(async () => { await load(); }); }}>Refresh</button></div>
            <div className="toolbar"><input aria-label="Search tenants" value={search} onChange={e => setSearch(e.target.value)}
              placeholder="Search by name or code..." /><span className="muted">{visible.length} result(s)</span></div>
            <div className="table-scroll"><table><thead><tr><th>Tenant</th><th>Code</th><th>Status</th><th>Created</th><th>Actions</th></tr></thead>
              <tbody>{visible.map(t => <tr key={t.id}><td><strong>{t.name}</strong></td><td><span className="code">{t.code}</span></td>
                <td><span className={t.isActive ? 'pill active' : 'pill inactive'}>{t.isActive ? 'Active' : 'Inactive'}</span></td>
                <td>{new Date(t.createdAt).toLocaleDateString()}</td>
                <td className="actions"><button className="outline tiny" disabled={busy} onClick={() => beginEdit(t)}>Edit</button>
                  <button className="danger tiny" disabled={busy} onClick={() => { void removeTenant(t); }}>Delete</button></td></tr>)}</tbody>
            </table></div>
            {visible.length === 0 && <div className="empty">No tenants found. Create your first tenant above.</div>}
          </section>
          </> : <Business key={page} token={session.token} tenants={tenants} initialKind={page}/> }
          <footer className="page-footer">FenixERP · Demo build · Powered by React &amp; ASP.NET Core</footer>
        </main>
      </div>
    </div>
  );
}

createRoot(document.getElementById('root')!).render(<App />);
