import { StrictMode, useEffect, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { ArrowRight, CalendarDays, CalendarRange, LogOut, Ticket, UsersRound } from 'lucide-react';
import { api } from './api';
import { Feedback, Field, Loading, localZone, PageHeader, useApi } from './common';
import { AttendeeEvent, EventList, Registrations } from './events';
import { EventEditor } from './organizer';
import './styles.css';

function Brand() {
  return <span className="brand"><span className="brand-icon"><CalendarRange size={22} aria-hidden="true" /></span>ClubFlow</span>;
}

function SignIn({ onSignIn, notice }) {
  const [error, setError] = useState(null);
  const [busy, setBusy] = useState(false);

  async function submit(event) {
    event.preventDefault();
    const body = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true);
    setError(null);
    try {
      const { data } = await api('/auth/login', { method: 'POST', body });
      onSignIn(data);
    } catch (failure) {
      setError(failure);
    } finally {
      setBusy(false);
    }
  }

  return <div className="login-layout">
    <aside className="login-intro">
      <Brand />
      <div>
        <h1>Campus events, all in one place.</h1>
        <p>Plan club events, find upcoming workshops, and manage your registrations.</p>
      </div>
      <div className="login-features">
        <span><CalendarDays size={18} aria-hidden="true" /> Campus events</span>
        <span><UsersRound size={18} aria-hidden="true" /> Student clubs</span>
      </div>
    </aside>
    <main className="login-main">
      <section className="login-form">
        <h2>Sign in to ClubFlow</h2>
        <p>Use your club account to continue.</p>
        <Feedback error={error} kind="info">{notice}</Feedback>
        <form onSubmit={submit}>
          <Field name="email" label="Email address">
            <input id="email" name="email" type="email" autoComplete="username" required maxLength={254} />
          </Field>
          <Field name="password" label="Password">
            <input id="password" name="password" type="password" autoComplete="current-password" required maxLength={256} />
          </Field>
          <button className="button primary" disabled={busy}>
            {busy ? 'Signing in…' : 'Sign in'} <ArrowRight size={18} aria-hidden="true" />
          </button>
        </form>
      </section>
    </main>
  </div>;
}

function Shell({ user, route, onSignOut, children }) {
  const organizer = user.role === 'Organizer';
  const onRegistrations = route === 'registrations';
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(null);

  async function signOut() {
    setBusy(true);
    setError(null);
    try {
      await api('/auth/logout', { method: 'POST' });
      onSignOut();
    } catch (failure) {
      if (failure.status === 401) onSignOut();
      else setError(failure);
    } finally {
      setBusy(false);
    }
  }

  return <div className="workspace">
    <a className="skip-link" href="#main-content" onClick={(event) => {
      event.preventDefault();
      document.getElementById('main-content').focus();
    }}>Skip to content</a>
    <aside className="sidebar">
      <a className="brand-link" href="#/events"><Brand /></a>
      <nav aria-label="Main navigation">
        <a href="#/events" aria-current={!onRegistrations ? 'page' : undefined}>
          <CalendarDays size={19} aria-hidden="true" /> {organizer ? 'My events' : 'Browse events'}
        </a>
        {!organizer && <a href="#/registrations" aria-current={onRegistrations ? 'page' : undefined}>
          <Ticket size={19} aria-hidden="true" /> My registrations
        </a>}
      </nav>
      <section className="account" aria-label="Your account">
        <span className="account-avatar" aria-hidden="true">{user.role[0]}</span>
        <div><strong>{user.role}</strong><small title={user.email}>{user.email}</small></div>
        <button className="icon-button" aria-label="Sign out" title="Sign out" onClick={signOut} disabled={busy}>
          <LogOut size={18} aria-hidden="true" />
        </button>
      </section>
    </aside>
    <main className="workspace-main" id="main-content" tabIndex={-1}>
      <div className="topline"><span>{organizer ? 'Organizer workspace' : 'Attendee workspace'}</span><span>Times shown in {localZone}</span></div>
      <div className="content"><Feedback error={error} />{children}</div>
    </main>
  </div>;
}

function readRoute() {
  return window.location.hash.slice(2).replace(/\/$/, '') || 'events';
}

function App() {
  const initial = useApi('/auth/me');
  const [session, setSession] = useState(undefined);
  const [route, setRoute] = useState(readRoute);
  const [notice, setNotice] = useState('');
  const sessionUser = session === undefined ? initial.data : session;

  useEffect(() => {
    const change = () => {
      setRoute(readRoute());
      window.scrollTo(0, 0);
    };
    const expire = () => {
      setSession(null);
      setNotice('Your session expired. Sign in to continue.');
    };
    window.addEventListener('hashchange', change);
    window.addEventListener('clubflow:session-expired', expire);
    return () => {
      window.removeEventListener('hashchange', change);
      window.removeEventListener('clubflow:session-expired', expire);
    };
  }, []);

  if (session === undefined && initial.loading) return <Loading>Opening ClubFlow…</Loading>;
  if (!sessionUser) return <SignIn notice={notice || (initial.error?.status !== 401 ? initial.error?.message : undefined)}
    onSignIn={(user) => { setNotice(''); setSession(user); window.location.hash = '/events'; }} />;
  const organizer = sessionUser.role === 'Organizer';
  const eventId = Number(/^events\/(\d+)$/.exec(route)?.[1]);
  let screen;
  if (route === 'events') screen = <EventList organizer={organizer} />;
  else if (organizer && route === 'events/new') screen = <EventEditor key="new" />;
  else if (!organizer && route === 'registrations') screen = <Registrations />;
  else if (eventId > 0) screen = organizer
    ? <EventEditor key={eventId} eventId={eventId} />
    : <AttendeeEvent key={eventId} eventId={eventId} />;
  else screen = <PageHeader title="Page unavailable" back={{ href: '#/events', label: 'Back to events' }} />;

  return <Shell route={route} user={sessionUser} onSignOut={() => setSession(null)}>{screen}</Shell>;
}

createRoot(document.getElementById('root')).render(<StrictMode><App /></StrictMode>);
