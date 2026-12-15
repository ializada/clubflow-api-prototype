import { useState } from 'react';
import { Check, Plus, Send, Sparkles, Trash2 } from 'lucide-react';
import { api } from './api';
import { Feedback, Field, Loading, localInput, PageHeader, useApi, utcInput } from './common';

const back = { href: '#/events', label: 'Back to my events' };
const eventFields = [
  { name: 'title', label: 'Event title', minLength: 3, maxLength: 100, wide: true },
  { name: 'description', label: 'Description', maxLength: 1000, wide: true },
  { name: 'location', label: 'Location', maxLength: 150, wide: true },
  { name: 'startTimeUtc', label: 'Starts', type: 'datetime-local' },
  { name: 'endTimeUtc', label: 'Ends', type: 'datetime-local' },
  { name: 'capacity', label: 'Capacity', type: 'number', min: 1, max: 2147483647 },
  { name: 'expectedAttendance', label: 'Expected attendance (optional)', type: 'number', min: 0, max: 2147483647 },
];

function initialFields(event) {
  return Object.fromEntries(eventFields.map(({ name, type }) =>
    [name, type === 'datetime-local' ? localInput(event?.[name]) : String(event?.[name] ?? '')]));
}

export function EventEditor({ eventId }) {
  const { data, error, loading } = useApi(eventId ? `/events/${eventId}` : null);
  if (loading) return <Loading>Loading event…</Loading>;
  if (error) return <><PageHeader title="Event unavailable" back={back} /><Feedback error={error} /></>;
  return <EventForm initial={data} />;
}

function EventForm({ initial }) {
  const [event, setEvent] = useState(initial);
  const [values, setValues] = useState(() => initialFields(initial));
  const [busy, setBusy] = useState('');
  const [error, setError] = useState(null);
  const [notice, setNotice] = useState('');
  const dirty = eventFields.some(({ name }) => values[name] !== initialFields(event)[name]);

  async function save(formEvent) {
    formEvent.preventDefault();
    setBusy('save');
    setError(null);
    setNotice('');
    try {
      const body = { ...values, startTimeUtc: utcInput(values.startTimeUtc), endTimeUtc: utcInput(values.endTimeUtc),
        capacity: Number(values.capacity), expectedAttendance: Number(values.expectedAttendance) };
      const { data } = await api(event ? `/events/${event.id}` : '/events', { method: event ? 'PUT' : 'POST', body });
      setEvent(data);
      setValues(initialFields(data));
      setNotice('Event details saved.');
      if (!event) window.location.hash = `/events/${data.id}`;
    } catch (failure) {
      setError(failure);
    } finally {
      setBusy('');
    }
  }

  async function publish() {
    setBusy('publish');
    setError(null);
    setNotice('');
    try {
      const { data } = await api(`/events/${event.id}/publish`, { method: 'PUT' });
      setEvent(data);
      setNotice('Event published. Attendees can now reserve a seat.');
    } catch (failure) {
      setError(failure);
    } finally {
      setBusy('');
    }
  }

  return <>
    <PageHeader title={event?.title ?? 'New event'} back={back} action={event && <span
      className={`badge ${event.status === 'Published' ? 'positive' : 'neutral'}`}>{event.status}</span>} />
    <section className="panel editor">
      <h2>Event details</h2>
      <Feedback error={error}>{notice}</Feedback>
      <form onSubmit={save}>
        <div className="form-grid">
          {eventFields.map(({ name, label, type, wide, ...limits }) => {
            const problem = error?.fields?.[name];
            const props = { id: name, name, value: values[name], ...limits, required: name !== 'expectedAttendance',
              'aria-invalid': !!problem, 'aria-describedby': problem ? `${name}-error` : undefined,
              onChange: (change) => setValues({ ...values, [name]: change.target.value }) };
            return <Field key={name} name={name} label={label} error={problem} wide={wide}>
              {name === 'description' ? <textarea {...props} rows={4} /> : <input {...props} type={type ?? 'text'} />}
            </Field>;
          })}
        </div>
        <div className="form-actions">
          <button className="button primary" disabled={!!busy}>{busy === 'save' ? 'Saving…' : event ? 'Save changes' : 'Save draft'}</button>
          {event?.status === 'Draft' && <button className="button secondary" type="button" onClick={publish} disabled={!!busy || dirty}>
            <Send size={16} aria-hidden="true" /> {busy === 'publish' ? 'Publishing…' : 'Publish event'}
          </button>}
          {event?.status === 'Draft' && dirty && <span className="muted">Save your changes before publishing.</span>}
        </div>
      </form>
    </section>
    {event && <Checklist eventId={event.id} />}
  </>;
}

function Checklist({ eventId }) {
  const { data, loading, error } = useApi(`/events/${eventId}/checklist`);
  if (loading) return <Loading>Loading checklist…</Loading>;
  if (error) return <Feedback error={error} />;
  return <ChecklistEditor eventId={eventId} initial={data.items} />;
}

function editItems(items) {
  return items.map((item) => ({ ...item, dueAtUtc: localInput(item.dueAtUtc), key: crypto.randomUUID() }));
}

function writeItems(items) {
  return items.map(({ text, dueAtUtc }) => ({ text, dueAtUtc: dueAtUtc ? utcInput(dueAtUtc) : null }));
}

function ChecklistEditor({ eventId, initial }) {
  const [items, setItems] = useState(() => editItems(initial));
  const [instruction, setInstruction] = useState('');
  const [suggested, setSuggested] = useState(null);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState(null);
  const [notice, setNotice] = useState('');
  const route = `/events/${eventId}/checklist`;

  async function perform(action) {
    setBusy(action);
    setError(null);
    setNotice('');
    try {
      const body = action === 'draft' ? undefined : { items: writeItems(items) };
      if (action === 'revise') body.instruction = instruction.trim();
      const { data } = await api(action === 'save' ? route : `${route}/${action}`,
        { method: action === 'save' ? 'PUT' : 'POST', body });
      if (action === 'save') {
        setItems(editItems(data.items));
        setSuggested(null);
        setNotice('Approved checklist saved.');
      } else {
        setSuggested(data.items);
      }
    } catch (failure) {
      setError(failure);
    } finally {
      setBusy('');
    }
  }

  function update(key, change) {
    setItems(items.map((item) => item.key === key ? { ...item, ...change } : item));
  }

  return <section className="panel editor checklist">
    <div className="section-heading">
      <div><h2>Preparation checklist</h2><p>Review and edit tasks before approving them for this event.</p></div>
      <button className="button accent" type="button" disabled={!!busy} onClick={() => perform('draft')}>
        <Sparkles size={17} aria-hidden="true" /> {busy === 'draft' ? 'Generating…' : 'Generate draft'}
      </button>
    </div>
    <Feedback error={error}>{notice}</Feedback>
    {suggested && <section className="suggestions" aria-label="AI suggestions" aria-live="polite">
      <h3>Review suggestions</h3>
      <ol>{suggested.map((item, index) => <li key={index}>{item.text}
        {item.dueAtUtc && <small>Due {new Date(item.dueAtUtc).toLocaleString()}</small>}</li>)}</ol>
      <div className="form-actions">
        <button className="button accent" onClick={() => { setItems(editItems(suggested)); setSuggested(null); }}>Use suggestions</button>
        <button className="button secondary" onClick={() => setSuggested(null)}>Keep current checklist</button>
      </div>
    </section>}
    {items.length === 0 && <p className="muted">No checklist items yet. Add a task or generate a draft.</p>}
    <form onSubmit={(event) => { event.preventDefault(); perform('save'); }}>
      {items.map((item, index) => <div className="checklist-item" key={item.key}>
        <Field name={`task-${item.key}`} label={`Task ${index + 1}`} error={error?.fields?.[`items[${index}].text`]}>
          <input id={`task-${item.key}`} value={item.text} required maxLength={200}
            disabled={!!busy} onChange={(event) => update(item.key, { text: event.target.value })} />
        </Field>
        <Field name={`due-${item.key}`} label="Deadline (optional)" error={error?.fields?.[`items[${index}].dueAtUtc`]}>
          <input id={`due-${item.key}`} type="datetime-local" value={item.dueAtUtc} disabled={!!busy}
            onChange={(event) => update(item.key, { dueAtUtc: event.target.value })} />
        </Field>
        <button className="icon-button" type="button" aria-label={`Remove task ${index + 1}`} disabled={!!busy}
          onClick={() => setItems(items.filter((entry) => entry.key !== item.key))}><Trash2 size={17} aria-hidden="true" /></button>
      </div>)}
      <div className="form-actions">
        <button className="button secondary" type="button" disabled={!!busy || items.length >= 15}
          onClick={() => setItems([...items, ...editItems([{ text: '', dueAtUtc: null }])])}>
          <Plus size={17} aria-hidden="true" /> Add task
        </button>
        <button className="button primary" disabled={!!busy}><Check size={17} aria-hidden="true" />
          {busy === 'save' ? 'Saving…' : 'Approve and save'}
        </button>
      </div>
    </form>
    {items.length > 0 && <div className="revise-row">
      <Field name="instruction" label="Revision instruction">
        <input id="instruction" value={instruction} onChange={(event) => setInstruction(event.target.value)} maxLength={500}
          disabled={!!busy} placeholder="For example, adapt this for a team of two." />
      </Field>
      <button className="button accent" type="button" onClick={() => perform('revise')}
        disabled={!!busy || !instruction.trim() || items.some((item) => !item.text.trim())}>
        <Sparkles size={17} aria-hidden="true" /> {busy === 'revise' ? 'Revising…' : 'Revise with AI'}
      </button>
    </div>}
  </section>;
}
