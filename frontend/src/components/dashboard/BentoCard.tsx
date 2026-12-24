import type { ReactNode } from 'react';

interface BentoCardProps {
  className?: string;
  children: ReactNode;
  tone?: 'default' | 'lavender' | 'peach' | 'mint' | 'sky' | 'amber';
}

export function BentoCard({ className = '', children, tone = 'default' }: BentoCardProps) {
  return <section className={`bento-card bento-${tone} ${className}`}>{children}</section>;
}
