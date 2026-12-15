import { useEffect, useState } from 'react';
import { ArrowLeft, ChevronLeft, ChevronRight, CircleAlert } from 'lucide-react';
import { api } from './api';

const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
const day = new Intl.DateTimeFormat(undefined, { dateStyle: 'full' });
const clock = new Intl.DateTimeFormat(undefined, { timeStyle: 'short' });

export const dateTime = (value) => date.format(new Date(value));
export const eventDate = (value) => day.format(new Date(value));
export const eventTime = (value) => clock.format(new Date(value));
export const localZone = Intl.DateTimeFormat().resolvedOptions().timeZone;

export function localInput(value) {
  if (!value) return '';
  const instant = new Date(value);
  return new Date(instant.getTime() - instant.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
}

export function utcInput(value) {
  return new Date(value).toISOString();
}

export function useApi(path, revision = 0) {
  const [state, setState] = useState({ path: null, revision: -1, loading: true });
  useEffect(() => {
    if (!path) return;
    const controller = new AbortController();
    api(path, { signal: controller.signal })
      .then((result) => !controller.signal.aborted && setState({ path, revision, ...result }))
      .catch((error) => !controller.signal.aborted && setState({ path, revision, error }));
    return () => controller.abort();
  }, [path, revision]);
  if (!path) return {};
  return state.path === path && state.revision === revision ? state : { loading: true };
}

export function Feedback({ error, children, kind = 'success' }) {
  if (!error && !children) return null;
  return (
    <div className={`feedback ${error ? 'error' : kind}`} role={error ? 'alert' : 'status'}>
      {error && <CircleAlert size={18} aria-hidden="true" />}
      <span>{error ? error.message : children}</span>
    </div>
  );
}

export function Loading({ children = 'Loading…' }) {
  return <div className="panel state" role="status">{children}</div>;
}

export function Empty({ icon: Icon, title, children }) {
  return <div className="panel state">
    {Icon && <span className="state-icon"><Icon size={24} aria-hidden="true" /></span>}
    <h2>{title}</h2>
    {children && <p>{children}</p>}
  </div>;
}

export function PageHeader({ title, description, action, back }) {
  return <header className="page-header">
    {back && <a className="back-link" href={back.href}><ArrowLeft size={17} aria-hidden="true" /> {back.label}</a>}
    <div className="heading-row">
      <div><h1>{title}</h1>{description && <p>{description}</p>}</div>
      {action}
    </div>
  </header>;
}

export function Pager({ meta, setPage }) {
  if (!meta || meta.total <= meta.perPage) return null;
  const pages = Math.ceil(meta.total / meta.perPage);
  return <nav className="pager" aria-label="Pagination">
    <button className="button secondary" disabled={meta.page <= 1} onClick={() => setPage(meta.page - 1)}>
      <ChevronLeft size={16} aria-hidden="true" /> Previous
    </button>
    <span>Page {meta.page} of {pages}</span>
    <button className="button secondary" disabled={meta.page >= pages} onClick={() => setPage(meta.page + 1)}>
      Next <ChevronRight size={16} aria-hidden="true" />
    </button>
  </nav>;
}

export function Field({ label, name, error, children, wide = false }) {
  return <div className={`field${wide ? ' wide' : ''}`}>
    <label htmlFor={name}>{label}</label>
    {children}
    {error && <span className="field-error" id={`${name}-error`}>{error}</span>}
  </div>;
}
