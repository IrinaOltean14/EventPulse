import React, { useEffect, useState, useRef } from 'react';
import * as signalR from '@microsoft/signalr';

interface Session {
  id: number;
  title: string;
  speaker: string;
  description: string;
  room: string;
  startTimeUtc: string;
  price: number;
  capacity: number;
}

interface ConfirmedTicket {
  bookingId: string;
  attendeeName: string;
  sessionName: string;
  status: string;
  badgeUrl: string;
}

interface AttendeeAppProps {
  token?: string;
  attendeeName?: string;
  attendeeEmail?: string;
  apiBaseUrl?: string;
}

export const AttendeeApp: React.FC<AttendeeAppProps> = ({
  token = '',
  attendeeName = localStorage.getItem('userFullName') || '',
  attendeeEmail = localStorage.getItem('userEmail') || '',
  apiBaseUrl = 'http://localhost:5000'
}) => {
  const [sessions, setSessions] = useState<Session[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [pendingBookingId, setPendingBookingId] = useState<string | null>(null);
  const [confirmedTicket, setConfirmedTicket] = useState<ConfirmedTicket | null>(null);
  const [badgeImage, setBadgeImage] = useState<{ bookingId: string; url: string } | null>(null);
  const [badgeLoadingId, setBadgeLoadingId] = useState<string | null>(null);
  const [badgeError, setBadgeError] = useState<{ bookingId: string; message: string } | null>(null);
  const [errorBanner, setErrorBanner] = useState<string | null>(null);
  const [connectionStatus, setConnectionStatus] = useState<string>('Disconnected');

  const hubConnectionRef = useRef<signalR.HubConnection | null>(null);

  // 1. Fetch initial catalog
  useEffect(() => {
    const fetchCatalog = async () => {
      try {
        const res = await fetch(`${apiBaseUrl}/api/sessions`);
        if (!res.ok) throw new Error(`HTTP error! status: ${res.status}`);
        const data = await res.json();
        setSessions(data);
      } catch (err: unknown) {
        setErrorBanner(`Failed to load sessions: ${getErrorMessage(err)}`);
      } finally {
        setLoading(false);
      }
    };

    fetchCatalog();
  }, [apiBaseUrl]);

  // 2. Setup SignalR connection for real-time updates
  useEffect(() => {
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`${apiBaseUrl}/hubs/notifications`, {
        accessTokenFactory: () => token || localStorage.getItem('token') || ''
      })
      .withAutomaticReconnect()
      .configureLogging(signalR.LogLevel.Information)
      .build();

    // Listen to real-time seat decrements when tickets finalize
    connection.on('OnCapacityUpdated', (update: { sessionId: number; remainingSeats: number }) => {
      setSessions((prev) =>
        prev.map((s) => (s.id === update.sessionId ? { ...s, capacity: update.remainingSeats } : s))
      );
    });

    // Catch truthful confirmation when TicketWorker finishes
    connection.on('OnTicketConfirmed', (ticket: ConfirmedTicket) => {
      setPendingBookingId(null);
      setConfirmedTicket(ticket);
    });

    connection
      .start()
      .then(() => setConnectionStatus('Connected'))
      .catch((err) => {
        console.error('SignalR connection error: ', err);
        setConnectionStatus('Offline');
      });

    hubConnectionRef.current = connection;

    return () => {
      connection.stop();
    };
  }, [apiBaseUrl, token]);

  useEffect(() => {
    if (!confirmedTicket) return;

    let cancelled = false;
    let objectUrl: string | null = null;
    const activeToken = token || localStorage.getItem('token');

    const fetchBadge = async () => {
      setBadgeLoadingId(confirmedTicket.bookingId);
      setBadgeError(null);

      try {
        const response = await fetch(`${apiBaseUrl}${confirmedTicket.badgeUrl}`, {
          headers: activeToken ? { Authorization: `Bearer ${activeToken}` } : {}
        });
        if (!response.ok) {
          throw new Error(`Badge request failed with status ${response.status}.`);
        }

        const image = await response.blob();
        if (!image.type.startsWith('image/')) {
          throw new Error('The badge service returned an invalid image.');
        }

        objectUrl = URL.createObjectURL(image);
        if (!cancelled) {
          setBadgeImage({ bookingId: confirmedTicket.bookingId, url: objectUrl });
        }
      } catch (err: unknown) {
        if (!cancelled) {
          setBadgeError({
            bookingId: confirmedTicket.bookingId,
            message: getErrorMessage(err, 'Unable to load badge.')
          });
        }
      } finally {
        if (!cancelled) setBadgeLoadingId(null);
      }
    };

    fetchBadge();

    return () => {
      cancelled = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [apiBaseUrl, confirmedTicket, token]);

  // 3. Initiate booking
  const handleBook = async (session: Session) => {
    setErrorBanner(null);

    const activeToken = token || localStorage.getItem('token');
    if (!activeToken) {
      setErrorBanner('Authentication required. Please log in first via the Shell navigation.');
      return;
    }

    try {
      const response = await fetch(`${apiBaseUrl}/api/bookings`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${activeToken}`
        },
        body: JSON.stringify({
          attendeeName,
          attendeeEmail,
          sessionId: session.id,
          sessionName: session.title,
          amount: session.price
        })
      });

      if (response.status === 202) {
        const payload = await response.json();
        setPendingBookingId(payload.bookingId);
      } else if (response.status === 409) {
        const errPayload = await response.json();
        setErrorBanner(errPayload.message || 'Session is sold out.');
      } else if (response.status === 401) {
        setErrorBanner('Unauthorized. Your session may have expired.');
      } else {
        setErrorBanner(`Booking failed with status: ${response.status}`);
      }
    } catch (err: unknown) {
      setErrorBanner(`Network error: ${getErrorMessage(err)}`);
    }
  };

  return (
    <div style={styles.container}>
      <header style={styles.header}>
        <div>
          <h2 style={{ margin: 0, color: '#0f172a' }}>Conference Sessions</h2>
          <p style={{ margin: '4px 0 0', color: '#64748b', fontSize: '14px' }}>
            Browse sessions and book tickets with live seat availability.
          </p>
        </div>
        <div style={styles.statusBadge(connectionStatus === 'Connected')}>
          ● Real-time Sync: {connectionStatus}
        </div>
      </header>

      {errorBanner && <div style={styles.error}>{errorBanner}</div>}

      {/* Confirmation & QR Modal Card */}
      {confirmedTicket && (
        <div style={styles.modal}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <h3 style={{ margin: 0, color: '#15803d' }}>✓ Booking Confirmed!</h3>
            <button style={styles.closeBtn} onClick={() => setConfirmedTicket(null)}>✕</button>
          </div>
          <p style={{ margin: '8px 0', fontSize: '14px', color: '#334155' }}>
            Pass issued for <strong>{confirmedTicket.attendeeName}</strong> on talk: <em>{confirmedTicket.sessionName}</em>.
          </p>
          <div style={styles.badgeWrapper}>
            {badgeLoadingId === confirmedTicket.bookingId && (
              <span style={{ color: '#64748b' }}>Generating badge...</span>
            )}
            {badgeImage?.bookingId === confirmedTicket.bookingId && (
              <img
                src={badgeImage.url}
                alt="Attendee Badge QR"
                style={{ width: '200px', height: '200px', borderRadius: '4px' }}
              />
            )}
            {badgeError?.bookingId === confirmedTicket.bookingId && (
              <span role="alert" style={{ color: '#b91c1c' }}>{badgeError.message}</span>
            )}
            <span style={{ fontSize: '11px', color: '#64748b', marginTop: '6px' }}>
              Rendered on-demand by FaaS (BadgeFunction)
            </span>
          </div>
        </div>
      )}

      {/* Pending status banner while RabbitMQ is executing */}
      {pendingBookingId && (
        <div style={styles.pendingBanner}>
          <div style={styles.spinner}></div>
          <div>
            <strong>Processing your booking...</strong>
            <div style={{ fontSize: '12px', color: '#64748b' }}>
              `TicketWorker` is generating receipt & security stamp. Awaiting SignalR push notification...
            </div>
          </div>
        </div>
      )}

      {/* Catalog listing */}
      {loading ? (
        <div style={{ padding: '24px', textAlign: 'center', color: '#64748b' }}>Loading catalog...</div>
      ) : (
        <div style={styles.grid}>
          {sessions.map((session) => {
            const isSoldOut = session.capacity <= 0;
            return (
              <div key={session.id} style={styles.card}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start' }}>
                  <h4 style={{ margin: 0, fontSize: '16px', color: '#1e293b' }}>{session.title}</h4>
                  <span style={styles.capacityBadge(isSoldOut)}>
                    {isSoldOut ? 'SOLD OUT' : `${session.capacity} seats left`}
                  </span>
                </div>

                <div style={{ margin: '8px 0', fontSize: '13px', color: '#475569' }}>
                  <div><strong>Speaker:</strong> {session.speaker}</div>
                  <div><strong>Room:</strong> {session.room}</div>
                  <div><strong>Time:</strong> {new Date(session.startTimeUtc).toLocaleString()}</div>
                </div>

                <p style={{ fontSize: '13px', color: '#64748b', margin: '8px 0 16px' }}>
                  {session.description}
                </p>

                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: 'auto' }}>
                  <span style={{ fontWeight: 'bold', fontSize: '16px', color: '#0f172a' }}>
                    ${session.price.toFixed(2)}
                  </span>
                  <button
                    disabled={isSoldOut || !!pendingBookingId}
                    style={styles.bookButton(isSoldOut || !!pendingBookingId)}
                    onClick={() => handleBook(session)}
                  >
                    {isSoldOut ? 'Full' : pendingBookingId ? 'Queued...' : 'Book Ticket'}
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
};

export default AttendeeApp;

function getErrorMessage(error: unknown, fallback = 'An unexpected error occurred.'): string {
  return error instanceof Error ? error.message : fallback;
}

const styles = {
  container: { fontFamily: 'system-ui, -apple-system, sans-serif', maxWidth: '1000px', margin: '0 auto' },
  header: { display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '20px', borderBottom: '1px solid #e2e8f0', paddingBottom: '12px' },
  statusBadge: (connected: boolean) => ({
    fontSize: '12px',
    padding: '4px 8px',
    borderRadius: '12px',
    background: connected ? '#dcfce7' : '#fee2e2',
    color: connected ? '#166534' : '#991b1b',
    fontWeight: 600
  }),
  grid: { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(300px, 1fr))', gap: '16px' },
  card: { background: '#ffffff', border: '1px solid #e2e8f0', borderRadius: '8px', padding: '16px', display: 'flex', flexDirection: 'column', boxShadow: '0 1px 3px rgba(0,0,0,0.05)' },
  capacityBadge: (soldOut: boolean) => ({
    fontSize: '11px',
    fontWeight: 700,
    padding: '3px 6px',
    borderRadius: '4px',
    background: soldOut ? '#fee2e2' : '#f1f5f9',
    color: soldOut ? '#b91c1c' : '#334155'
  }),
  bookButton: (disabled: boolean) => ({
    background: disabled ? '#94a3b8' : '#2563eb',
    color: '#ffffff',
    border: 'none',
    padding: '8px 14px',
    borderRadius: '6px',
    cursor: disabled ? 'not-allowed' : 'pointer',
    fontWeight: 600,
    fontSize: '13px'
  }),
  error: { background: '#fee2e2', border: '1px solid #ef4444', color: '#b91c1c', padding: '10px 14px', borderRadius: '6px', marginBottom: '16px', fontSize: '14px' },
  modal: { background: '#f0fdf4', border: '1px solid #86efac', borderRadius: '8px', padding: '16px', marginBottom: '20px' },
  closeBtn: { background: 'transparent', border: 'none', cursor: 'pointer', fontSize: '16px', color: '#64748b' },
  badgeWrapper: { display: 'flex', flexDirection: 'column', alignItems: 'center', marginTop: '12px' },
  pendingBanner: { display: 'flex', alignItems: 'center', gap: '12px', background: '#eff6ff', border: '1px solid #bfdbfe', padding: '12px 16px', borderRadius: '8px', marginBottom: '16px' },
  spinner: { width: '18px', height: '18px', border: '3px solid #bfdbfe', borderTop: '3px solid #2563eb', borderRadius: '50%', animation: 'spin 1s linear infinite' }
} satisfies {
  container: React.CSSProperties;
  header: React.CSSProperties;
  statusBadge: (connected: boolean) => React.CSSProperties;
  grid: React.CSSProperties;
  card: React.CSSProperties;
  capacityBadge: (soldOut: boolean) => React.CSSProperties;
  bookButton: (disabled: boolean) => React.CSSProperties;
  error: React.CSSProperties;
  modal: React.CSSProperties;
  closeBtn: React.CSSProperties;
  badgeWrapper: React.CSSProperties;
  pendingBanner: React.CSSProperties;
  spinner: React.CSSProperties;
};