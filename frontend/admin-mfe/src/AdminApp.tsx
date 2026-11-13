import React, { useEffect, useState, useRef } from 'react';
import * as signalR from '@microsoft/signalr';

interface SessionOverview {
  id: number;
  title: string;
  speaker: string;
  room: string;
  price: number;
  remainingCapacity: number;
  isSoldOut: boolean;
}

interface CapacityAlert {
  sessionId: number;
  sessionTitle: string;
  reservedSeats: number;
  maxCapacity: number;
  occupancyPercentage: number;
  severity: 'Warning' | 'Critical';
  timestamp: string;
}

interface LiveFeedEvent {
  id: string;
  type: string;
  session: string;
  attendee: string;
  timestamp: string;
}

interface AdminAppProps {
  token?: string;
  apiBaseUrl?: string;
}

export const AdminApp: React.FC<AdminAppProps> = ({
  token = '',
  apiBaseUrl = 'http://localhost:5000'
}) => {
  const [sessions, setSessions] = useState<SessionOverview[]>([]);
  const [alerts, setAlerts] = useState<CapacityAlert[]>([]);
  const [feed, setFeed] = useState<LiveFeedEvent[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [errorBanner, setErrorBanner] = useState<string | null>(null);
  const [connectionStatus, setConnectionStatus] = useState<string>('Disconnected');

  const hubConnectionRef = useRef<signalR.HubConnection | null>(null);

  // 1. Fetch Session Catalog / Overview
  const fetchOverview = async () => {
    const activeToken = token || localStorage.getItem('token');
    try {
      const res = await fetch(`${apiBaseUrl}/api/admin/overview`, {
        headers: activeToken ? { Authorization: `Bearer ${activeToken}` } : {}
      });

      if (!res.ok) {
        // Fallback to public sessions endpoint if admin overview isn't loaded
        const fallbackRes = await fetch(`${apiBaseUrl}/api/sessions`);
        if (!fallbackRes.ok) throw new Error(`HTTP error ${res.status}`);
        const fallbackData = await fallbackRes.json();
        setSessions(
          fallbackData.map((s: any) => ({
            id: s.id,
            title: s.title,
            speaker: s.speaker,
            room: s.room,
            price: s.price,
            remainingCapacity: s.capacity,
            isSoldOut: s.capacity <= 0
          }))
        );
        return;
      }

      const data = await res.json();
      setSessions(data.sessions || []);
    } catch (err: any) {
      setErrorBanner(`Failed to load admin data: ${err.message}`);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchOverview();
  }, [apiBaseUrl, token]);

  // 2. Setup Real-Time SignalR Listeners
  useEffect(() => {
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`${apiBaseUrl}/hubs/notifications`, {
        accessTokenFactory: () => token || localStorage.getItem('token') || ''
      })
      .withAutomaticReconnect()
      .build();

    // Catch capacity changes (updates seat numbers live)
    connection.on('OnCapacityUpdated', (update: { sessionId: number; remainingSeats: number }) => {
      setSessions((prev) =>
        prev.map((s) =>
          s.id === update.sessionId
            ? { ...s, remainingCapacity: update.remainingSeats, isSoldOut: update.remainingSeats <= 0 }
            : s
        )
      );
    });

    // Catch AnalyticsWorker threshold breach alerts
    connection.on('OnSessionNearingCapacityAlert', (alert: CapacityAlert) => {
      setAlerts((prev) => [alert, ...prev.slice(0, 4)]); // Keep latest 5 alerts
    });

    // Catch ticket issue events from TicketWorker loopback
    connection.on('OnAdminLiveFeedUpdate', (feedItem: any) => {
      setFeed((prev) => [
        {
          id: Math.random().toString(),
          type: feedItem.type || 'Booking',
          session: feedItem.session,
          attendee: feedItem.attendee,
          timestamp: feedItem.timestamp || new Date().toISOString()
        },
        ...prev.slice(0, 19)
      ]);
    });

    connection
      .start()
      .then(() => setConnectionStatus('Connected'))
      .catch((err) => {
        console.error('SignalR connection failed:', err);
        setConnectionStatus('Offline');
      });

    hubConnectionRef.current = connection;

    return () => {
      connection.stop();
    };
  }, [apiBaseUrl, token]);

  const dismissAlert = (index: number) => {
    setAlerts((prev) => prev.filter((_, i) => i !== index));
  };

  return (
    <div style={styles.container}>
      {/* Header */}
      <header style={styles.header}>
        <div>
          <h2 style={{ margin: 0, color: '#f8fafc' }}>Operations & Stream Monitor</h2>
          <p style={{ margin: '4px 0 0', color: '#94a3b8', fontSize: '13px' }}>
            Consuming real-time metrics emitted by AnalyticsWorker & Gateway.
          </p>
        </div>
        <div style={styles.statusBadge(connectionStatus === 'Connected')}>
          ● Telemetry: {connectionStatus}
        </div>
      </header>

      {errorBanner && <div style={styles.error}>{errorBanner}</div>}

      {/* 1. Real-Time AnalyticsWorker Alert Banners */}
      {alerts.length > 0 && (
        <section style={{ marginBottom: '20px' }}>
          {alerts.map((alert, idx) => (
            <div
              key={idx}
              style={{
                ...styles.alertCard,
                borderColor: alert.severity === 'Critical' ? '#ef4444' : '#f59e0b',
                background: alert.severity === 'Critical' ? '#450a0a' : '#451a03'
              }}
            >
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <span style={{ fontWeight: 'bold', color: alert.severity === 'Critical' ? '#fca5a5' : '#fcd34d' }}>
                  ⚠️ {alert.severity.toUpperCase()}: Session Nearing Capacity ({alert.occupancyPercentage}% Occupied)
                </span>
                <button style={styles.dismissBtn} onClick={() => dismissAlert(idx)}>✕</button>
              </div>
              <p style={{ margin: '6px 0 0', fontSize: '13px', color: '#e2e8f0' }}>
                <strong>{alert.sessionTitle}</strong> has booked {alert.reservedSeats} of {alert.maxCapacity} seats.
              </p>
            </div>
          ))}
        </section>
      )}

      {/* 2. Main Dashboard Split Layout */}
      <div style={styles.dashboardSplit}>
        {/* Left Pane: Sessions Overview */}
        <div style={{ flex: '2' }}>
          <h3 style={{ color: '#e2e8f0', marginTop: 0 }}>Active Sessions</h3>
          {loading ? (
            <div style={{ color: '#94a3b8' }}>Loading session metrics...</div>
          ) : (
            <div style={styles.tableWrapper}>
              <table style={styles.table}>
                <thead>
                  <tr style={{ textAlign: 'left', borderBottom: '1px solid #334155', color: '#94a3b8' }}>
                    <th style={styles.th}>Session</th>
                    <th style={styles.th}>Room</th>
                    <th style={styles.th}>Speaker</th>
                    <th style={styles.th}>Remaining</th>
                    <th style={styles.th}>Status</th>
                  </tr>
                </thead>
                <tbody>
                  {sessions.map((s) => (
                    <tr key={s.id} style={{ borderBottom: '1px solid #1e293b' }}>
                      <td style={styles.td}><strong>{s.title}</strong></td>
                      <td style={styles.td}>{s.room}</td>
                      <td style={styles.td}>{s.speaker}</td>
                      <td style={styles.td}>{s.remainingCapacity}</td>
                      <td style={styles.td}>
                        <span style={styles.tableBadge(s.isSoldOut)}>
                          {s.isSoldOut ? 'Sold Out' : 'Active'}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>

        {/* Right Pane: Live Broker Audit Ticker */}
        <div style={{ flex: '1', minWidth: '320px' }}>
          <h3 style={{ color: '#e2e8f0', marginTop: 0 }}>User Events Live Feed</h3>
          <div style={styles.feedBox}>
            {feed.length === 0 ? (
              <div style={{ color: '#64748b', fontSize: '12px' }}>Awaiting new event traffic...</div>
            ) : (
              feed.map((item) => (
                <div key={item.id} style={styles.feedRow}>
                  <div style={{ color: '#38bdf8', fontSize: '11px' }}>
                    [{new Date(item.timestamp).toLocaleTimeString()}] {item.type}
                  </div>
                  <div style={{ color: '#f8fafc', fontSize: '12px', marginTop: '2px' }}>
                    <strong>{item.attendee}</strong> booked <em>{item.session}</em>
                  </div>
                </div>
              ))
            )}
          </div>
        </div>
      </div>
    </div>
  );
};

export default AdminApp;

const styles: Record<string, any> = {
  container: { fontFamily: 'system-ui, -apple-system, sans-serif', maxWidth: '1200px', margin: '0 auto', color: '#f8fafc' },
  header: { display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '20px', borderBottom: '1px solid #334155', paddingBottom: '12px' },
  statusBadge: (connected: boolean) => ({
    fontSize: '12px',
    padding: '4px 10px',
    borderRadius: '12px',
    background: connected ? '#064e3b' : '#7f1d1d',
    color: connected ? '#6ee7b7' : '#fca5a5',
    fontWeight: 600
  }),
  alertCard: { border: '1px solid', padding: '12px 16px', borderRadius: '8px', marginBottom: '10px' },
  dismissBtn: { background: 'transparent', border: 'none', color: '#94a3b8', cursor: 'pointer', fontSize: '14px' },
  dashboardSplit: { display: 'flex', gap: '24px', flexWrap: 'wrap' },
  tableWrapper: { background: '#1e293b', borderRadius: '8px', overflow: 'hidden', border: '1px solid #334155' },
  table: { width: '100%', borderCollapse: 'collapse', fontSize: '13px' },
  th: { padding: '10px 14px' },
  td: { padding: '10px 14px' },
  tableBadge: (soldOut: boolean) => ({
    fontSize: '11px',
    padding: '2px 6px',
    borderRadius: '4px',
    background: soldOut ? '#7f1d1d' : '#064e3b',
    color: soldOut ? '#fca5a5' : '#6ee7b7',
    fontWeight: 600
  }),
  feedBox: { background: '#020617', border: '1px solid #334155', borderRadius: '8px', padding: '12px', height: '400px', overflowY: 'auto' },
  feedRow: { borderBottom: '1px solid #1e293b', paddingBottom: '8px', marginBottom: '8px' },
  error: { background: '#7f1d1d', color: '#fca5a5', padding: '10px 14px', borderRadius: '6px', marginBottom: '16px', fontSize: '13px' }
};