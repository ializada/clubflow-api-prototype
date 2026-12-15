import { useEffect, useState } from 'react';
import { ArrowDownRight, ArrowRight, CalendarDays, Clock3, MapPin, Plus, Ticket, UsersRound } from 'lucide-react';
import { api, registrationForEvent } from './api';
import { dateTime, Empty, eventDate, eventTime, Feedback, Loading, PageHeader, Pager, useApi } from './common';

const month = new Intl.DateTimeFormat(undefined, { month: 'short' });
const dayOfMonth = new Intl.DateTimeFormat(undefined, { day: 'numeric' });

function EventFacts({ event }) {
  return <ul className="event-facts">
    <li><CalendarDays size={17} aria-hidden="true" /> {eventDate(event.startTimeUtc)}</li>
    <li><Clock3 size={17} aria-hidden="true" /> {eventTime(event.startTimeUtc)} – {eventTime(event.endTimeUtc)}</li>
    <li><MapPin size={17} aria-hidden="true" /> {event.location}</li>
  </ul>;
}

function SeatStatus({ event }) {
  return <span className={`badge ${event.availableSeats ? 'positive' : 'warning'}`}>
    {event.availableSeats === 0 ? 'Full' : `${event.availableSeats} ${event.availableSeats === 1 ? 'seat' : 'seats'} available`}
  </span>;
}

function EventCard({ event, organizer }) {
  const start = new Date(event.startTimeUtc);
  return <article className="panel event-card">
    <div className="card-top">
      <div className="date-tile" aria-hidden="true"><strong>{dayOfMonth.format(start)}</strong><span>{month.format(start)}</span></div>
      {organizer && event.status === 'Draft' ? <span className="badge neutral">Draft</span> : <SeatStatus event={event} />}
    </div>
    <h2>{event.title}</h2>
    <p className="event-description">{event.description}</p>
    <EventFacts event={event} />
    <a className="card-link" aria-label={`${organizer ? 'Manage' : 'View'} ${event.title}`} href={`#/events/${event.id}`}>
      {organizer ? 'Manage event' : 'View event'} <ArrowRight size={17} aria-hidden="true" />
    </a>
  </article>;
}

export function EventList({ organizer }) {
  const [page, setPage] = useState(1);
  const [revision, setRevision] = useState(0);
  const { data, loading, error, meta } = useApi(`/events?page=${page}&perPage=12`, revision);
  return <>
    <PageHeader title={organizer ? 'My events' : 'Upcoming events'}
      description={organizer ? 'Create workshops, manage drafts, and publish events for your club.'
        : 'Discover campus workshops and reserve your place.'}
      action={organizer && <a className="button primary" href="#/events/new"><Plus size={18} aria-hidden="true" /> New event</a>} />
    {loading && <Loading>Loading events…</Loading>}
    {error && <div className="panel state"><Feedback error={error} /><button className="button secondary"
      onClick={() => setRevision(revision + 1)}>Try again</button></div>}
    {data?.length === 0 && <Empty icon={CalendarDays} title={organizer ? 'No events yet' : 'No upcoming events'}>
      {organizer ? 'Create your first event to start planning.' : 'Check back when the club publishes its next event.'}
    </Empty>}
    {!!data?.length && <div className="event-grid">{data.map((event) => <EventCard key={event.id} event={event} organizer={organizer} />)}</div>}
    <Pager meta={meta} setPage={setPage} />
  </>;
}

export function AttendeeEvent({ eventId }) {
  const [revision, setRevision] = useState(0);
  const { data: event, loading, error } = useApi(`/events/${eventId}`, revision);
  const [membership, setMembership] = useState({ loading: true });
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState(null);
  const [notice, setNotice] = useState('');
  useEffect(() => {
    const controller = new AbortController();
    registrationForEvent(eventId, controller.signal)
      .then((registration) => !controller.signal.aborted && setMembership({ registration }))
      .catch((problem) => !controller.signal.aborted && setMembership({ error: problem }));
    return () => controller.abort();
  }, [eventId]);

  async function register() {
    setBusy(true);
    setFailure(null);
    setNotice('');
    try {
      const { data } = await api(`/events/${eventId}/registrations`, { method: 'POST' });
      setMembership({ registration: data });
      setNotice('Your seat is reserved.');
      setRevision(revision + 1);
    } catch (problem) {
      setFailure(problem);
    } finally {
      setBusy(false);
    }
  }

  const back = { href: '#/events', label: 'Back to events' };
  if (loading) return <Loading>Loading event…</Loading>;
  if (error) return <><PageHeader title="Event unavailable" back={back} /><Feedback error={error} /></>;
  const registered = membership.registration?.status === 'Active';
  return <>
    <PageHeader title={event.title} back={back} />
    <div className="detail-grid">
      <section className="panel detail-card">
        <h2>About this event</h2>
        <p className="long-description">{event.description}</p>
        <EventFacts event={event} />
      </section>
      <section className="panel detail-card">
        <div className="section-heading"><h2>Registration</h2><SeatStatus event={event} /></div>
        <p className="capacity"><UsersRound size={18} aria-hidden="true" /> {event.capacity} total places</p>
        <Feedback error={failure}>{notice}</Feedback>
        {membership.loading && <p role="status">Checking your registration…</p>}
        <Feedback error={membership.error} />
        {registered ? <a className="button secondary" href="#/registrations">My registrations <ArrowDownRight size={17} aria-hidden="true" /></a>
          : <button className="button primary" onClick={register} disabled={busy || membership.loading}>
            <Ticket size={17} aria-hidden="true" /> {busy ? 'Reserving…' : 'Reserve a seat'}
          </button>}
      </section>
    </div>
  </>;
}

export function Registrations() {
  const [page, setPage] = useState(1);
  const [revision, setRevision] = useState(0);
  const { data, loading, error, meta } = useApi(`/registrations/me?page=${page}&perPage=12`, revision);
  const [selected, setSelected] = useState(null);
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState(null);
  const [notice, setNotice] = useState('');

  async function cancel(id) {
    setBusy(true);
    setFailure(null);
    setNotice('');
    try {
      await api(`/registrations/${id}/cancel`, { method: 'PUT' });
      setNotice('Registration cancelled. Your seat is available again.');
      setSelected(null);
      setRevision(revision + 1);
    } catch (problem) {
      setFailure(problem);
    } finally {
      setBusy(false);
    }
  }

  return <>
    <PageHeader title="My registrations" description="View your reservations and release a seat before the event starts." />
    <Feedback error={failure}>{notice}</Feedback>
    {loading && <Loading>Loading registrations…</Loading>}
    <Feedback error={error} />
    {data?.length === 0 && <Empty icon={Ticket} title="No registrations yet">Reserve a seat from the upcoming events list.</Empty>}
    {data?.map((registration) => {
      const { id, event, status } = registration;
      const canCancel = status === 'Active' && Date.parse(event.startTimeUtc) > Date.now();
      return <article className="panel registration" key={id}>
        <span className="state-icon"><Ticket size={22} aria-hidden="true" /></span>
        <div className="registration-info"><h2>{event.title}</h2><p>{dateTime(event.startTimeUtc)} · {event.location}</p></div>
        <span className={`badge ${status === 'Active' ? 'positive' : 'neutral'}`}>{status}</span>
        {canCancel && (selected === id ? <div className="cancel-actions">
          <button className="button danger" disabled={busy} onClick={() => cancel(id)}>Confirm cancellation</button>
          <button className="button secondary" disabled={busy} onClick={() => setSelected(null)}>Keep seat</button>
        </div> : <button className="button secondary" disabled={busy} onClick={() => setSelected(id)}>Cancel registration</button>)}
      </article>;
    })}
    <Pager meta={meta} setPage={setPage} />
  </>;
}
