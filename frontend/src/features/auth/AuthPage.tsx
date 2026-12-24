import { useState, type FormEvent } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { AlertCircle, Eye, EyeOff, KeyRound, Loader2, Moon, Sun } from 'lucide-react';
import { useAuth } from '../../lib/auth';
import { useTheme } from '../../lib/theme';
import './auth.css';

export function AuthPage() {
  const { loading, appUser, authError, login } = useAuth();
  const { theme, toggleTheme } = useTheme();
  const navigate = useNavigate();
  const location = useLocation();

  const [accessId, setAccessId] = useState('');
  const [showId, setShowId] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const fromPath =
    (location.state as { from?: { pathname?: string } } | null)?.from?.pathname || '/';

  if (!loading && appUser) {
    return <Navigate to={fromPath} replace />;
  }

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);

    const trimmed = accessId.trim();
    if (!trimmed) {
      setError('Please enter your Access ID.');
      return;
    }

    setSubmitting(true);
    try {
      const result = await login(trimmed);
      if (result.error) {
        setError(result.error);
        return;
      }
      setAccessId('');
      navigate(fromPath, { replace: true });
    } finally {
      setSubmitting(false);
    }
  };

  const isDark = theme === 'dark';
  const visibleError = error || authError;

  return (
    <div className="auth-shell">
      <button
        type="button"
        className="shell-icon-btn auth-theme-toggle"
        onClick={toggleTheme}
        aria-label={isDark ? 'Switch to light theme' : 'Switch to dark theme'}
        title={isDark ? 'Switch to light theme' : 'Switch to dark theme'}
      >
        {isDark ? <Sun size={18} /> : <Moon size={18} />}
      </button>

      <div className="auth-card">
        <div className="auth-brand">
          <img
            src="/logo.png"
            className="auth-brand-logo"
            alt=""
            width={38}
            height={38}
            aria-hidden="true"
          />
          <div>
            <span className="auth-brand-title">OVERRIDE</span>
            <span className="auth-brand-sub">Surpass Your Limits.</span>
          </div>
        </div>

        <div>
          <h1 className="auth-heading">Enter Access ID</h1>
          <p className="auth-description">
            Sign in with the Access ID provided by your administrator.
          </p>
        </div>

        {visibleError ? (
          <div className="auth-alert error" role="alert">
            <AlertCircle size={18} style={{ flexShrink: 0, marginTop: 1 }} />
            <span>{visibleError}</span>
          </div>
        ) : null}

        <form className="auth-form" onSubmit={(e) => void handleSubmit(e)}>
          <div className="auth-field">
            <label htmlFor="auth-access-id">Access ID</label>
            <div className="auth-input-wrap">
              <input
                id="auth-access-id"
                type={showId ? 'text' : 'password'}
                autoComplete="off"
                spellCheck={false}
                autoFocus
                required
                value={accessId}
                onChange={(e) => setAccessId(e.target.value)}
                placeholder="Enter your assigned Access ID"
                disabled={submitting}
              />
              <button
                type="button"
                className="auth-eye-btn"
                onClick={() => setShowId((prev) => !prev)}
                aria-label={showId ? 'Hide Access ID' : 'Show Access ID'}
              >
                {showId ? <EyeOff size={16} /> : <Eye size={16} />}
              </button>
            </div>
          </div>

          <button type="submit" className="auth-submit" disabled={submitting}>
            {submitting ? (
              <Loader2 size={17} className="spin" aria-hidden="true" />
            ) : (
              <KeyRound size={17} aria-hidden="true" />
            )}
            <span>{submitting ? 'Signing in...' : 'Sign in'}</span>
          </button>
        </form>
      </div>
    </div>
  );
}
