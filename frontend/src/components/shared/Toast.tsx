import { CheckCircle2, Info, X } from 'lucide-react';

interface ToastProps {
  message: string;
  tone?: 'success' | 'info';
  onDismiss: () => void;
}

export function Toast({ message, tone = 'info', onDismiss }: ToastProps) {
  return (
    <div className={`toast toast-${tone}`} role="status" aria-live="polite">
      {tone === 'success' ? <CheckCircle2 size={16} /> : <Info size={16} />}
      <span>{message}</span>
      <button
        type="button"
        className="toast-close"
        onClick={onDismiss}
        aria-label="Dismiss notification"
      >
        <X size={14} />
      </button>
    </div>
  );
}
