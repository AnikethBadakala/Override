import { useState } from 'react';
import { Link2, Link2Off, RefreshCw, ShieldAlert, CheckCircle2 } from 'lucide-react';

interface CapPartitionSimulationProps {
  initialValue: number;
  updatedValue: number;
}

type ConsistencyMode = 'CP' | 'AP';

export function CapPartitionSimulation({
  initialValue,
  updatedValue,
}: CapPartitionSimulationProps) {
  const [connected, setConnected] = useState(true);
  const [replicaA, setReplicaA] = useState(initialValue);
  const [replicaB, setReplicaB] = useState(initialValue);
  const [mode, setMode] = useState<ConsistencyMode>('CP');
  const [log, setLog] = useState<string[]>([
    `Initialized Replica A = ${initialValue}, Replica B = ${initialValue} (link healthy).`,
  ]);

  const appendLog = (entry: string) => {
    setLog((prev) => [entry, ...prev].slice(0, 6));
  };

  const handleToggleLink = () => {
    const nextConnected = !connected;
    setConnected(nextConnected);
    if (nextConnected) {
      setReplicaB(replicaA);
      appendLog(
        `Link restored. Reconciled Replica B from ${replicaB} to ${replicaA} (matches Replica A).`,
      );
    } else {
      appendLog('Network partition simulated: Replica A and Replica B are now disconnected.');
    }
  };

  const handleWriteA = () => {
    setReplicaA(updatedValue);
    if (connected) {
      setReplicaB(updatedValue);
      appendLog(
        `Write ${updatedValue} to A succeeded and replicated immediately to B (A=${updatedValue}, B=${updatedValue}).`,
      );
    } else {
      appendLog(
        `Write ${updatedValue} to A succeeded locally. B is unreachable and still holds ${replicaB}.`,
      );
    }
  };

  const handleReadB = () => {
    if (connected) {
      appendLog(`Read at B returned ${replicaB} (consistent and available).`);
      return;
    }

    if (mode === 'CP') {
      appendLog(
        `[CP] Read at B REJECTED: cannot guarantee linearizable value during partition (preserves Consistency, sacrifices Availability).`,
      );
    } else {
      appendLog(
        `[AP] Read at B returned ${replicaB}${
          replicaB !== replicaA ? ' (STALE!)' : ''
        } (preserves Availability, sacrifices Consistency).`,
      );
    }
  };

  const handleReset = () => {
    setConnected(true);
    setReplicaA(initialValue);
    setReplicaB(initialValue);
    setMode('CP');
    setLog([`Reset simulation: A=${initialValue}, B=${initialValue}, link healthy.`]);
  };

  const isDiverged = replicaA !== replicaB;

  return (
    <div className="sim-card">
      <div className="sim-header">
        <div>
          <span className="badge badge-lavender">Interactive Simulation</span>
          <h4>CAP Partition Simulator (cap-partition-v1)</h4>
        </div>
        <div className="sim-mode-toggle" role="group" aria-label="Partition behavior mode">
          <button
            type="button"
            className={`sim-mode-btn ${mode === 'CP' ? 'active' : ''}`}
            onClick={() => {
              setMode('CP');
              appendLog('Policy switched to CP (reject unverified reads during partition).');
            }}
          >
            CP Mode
          </button>
          <button
            type="button"
            className={`sim-mode-btn ${mode === 'AP' ? 'active' : ''}`}
            onClick={() => {
              setMode('AP');
              appendLog('Policy switched to AP (serve local value even if stale).');
            }}
          >
            AP Mode
          </button>
        </div>
      </div>

      <div className="sim-topology">
        <div className={`sim-node ${isDiverged ? 'diverged' : ''}`}>
          <span className="sim-node-label">Replica A (Writer)</span>
          <strong className="sim-node-val">{replicaA}</strong>
        </div>

        <div className={`sim-link ${connected ? 'healthy' : 'broken'}`}>
          {connected ? <Link2 size={18} /> : <Link2Off size={18} />}
          <span>{connected ? 'Connected' : 'Partitioned'}</span>
        </div>

        <div className={`sim-node ${isDiverged ? 'stale' : ''}`}>
          <span className="sim-node-label">
            Replica B (Reader){isDiverged ? ' · Stale' : ''}
          </span>
          <strong className="sim-node-val">{replicaB}</strong>
        </div>
      </div>

      <div className="sim-actions">
        <button type="button" className="btn btn-secondary" onClick={handleToggleLink}>
          {connected ? <Link2Off size={14} /> : <Link2 size={14} />}
          {connected ? 'Disconnect Replicas' : 'Reconnect & Reconcile'}
        </button>
        <button type="button" className="btn btn-primary" onClick={handleWriteA}>
          Write {updatedValue} to A
        </button>
        <button type="button" className="btn btn-peach" onClick={handleReadB}>
          Read from B ({mode})
        </button>
        <button type="button" className="btn btn-ghost" onClick={handleReset}>
          <RefreshCw size={14} /> Reset
        </button>
      </div>

      <div className="sim-status-note">
        {isDiverged ? (
          <>
            <ShieldAlert size={15} />
            <span>
              Replicas have diverged (A={replicaA}, B={replicaB}). Try reading from B in{' '}
              <strong>CP</strong> vs <strong>AP</strong> mode, then reconnect to reconcile.
            </span>
          </>
        ) : (
          <>
            <CheckCircle2 size={15} />
            <span>Replicas are in sync (both hold {replicaA}).</span>
          </>
        )}
      </div>

      <ul className="sim-log" aria-live="polite">
        {log.map((entry, idx) => (
          <li key={`${idx}-${entry.slice(0, 12)}`}>{entry}</li>
        ))}
      </ul>
    </div>
  );
}
