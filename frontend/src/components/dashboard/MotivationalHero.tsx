import type { QuoteItem } from '../../types/quote';
import { QuoteRotator } from './QuoteRotator';

interface MotivationalHeroProps {
  quotes: QuoteItem[];
}

export function MotivationalHero({ quotes }: MotivationalHeroProps) {
  return (
    <section className="hero-card" aria-label="Motivational quote">
      <div className="hero-content">
        <span className="hero-eyebrow">YOUR NEXT VERSION</span>
        <QuoteRotator quotes={quotes} />
        <p className="hero-subtext">Stay hungry. Stay disciplined. Stay obsessed.</p>
      </div>

      <div className="hero-illustration" aria-hidden="true">
        <svg viewBox="0 0 240 200" fill="none" xmlns="http://www.w3.org/2000/svg">
          <circle cx="176" cy="52" r="24" fill="#FFB579" fillOpacity="0.9" />
          <path
            d="M16 172L86 68L130 126L158 92L224 172H16Z"
            fill="#FFFFFF"
            fillOpacity="0.22"
          />
          <path
            d="M44 172L108 82L152 142L180 108L228 172H44Z"
            fill="#FFFFFF"
            fillOpacity="0.32"
          />
          <path d="M108 82L122 102L108 98L96 105L108 82Z" fill="#FFFFFF" fillOpacity="0.9" />
          <path
            d="M108 82V46M108 46L134 55L108 64"
            stroke="#FFF0DF"
            strokeWidth="3.5"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
          <path d="M108 46L134 55L108 64V46Z" fill="#FFB579" />
        </svg>
      </div>
    </section>
  );
}
