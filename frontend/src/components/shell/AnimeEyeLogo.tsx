import { useId, type RefObject } from 'react';

interface AnimeEyeLogoProps {
  imgRef?: RefObject<HTMLImageElement | null>;
  className?: string;
  size?: 'header' | 'auth';
}

export function AnimeEyeLogo({ imgRef, className = '', size = 'header' }: AnimeEyeLogoProps) {
  const rawId = useId();
  const clipId = `anime-eye-clip-${rawId.replace(/[^a-zA-Z0-9_-]/g, '')}`;
  const shadowId = `anime-eye-shadow-${rawId.replace(/[^a-zA-Z0-9_-]/g, '')}`;

  const dims =
    size === 'auth'
      ? { width: 82, height: 48, irisSize: 44, irisX: 43, irisY: 25 }
      : { width: 66, height: 39, irisSize: 36, irisX: 34, irisY: 20 };

  return (
    <span className={`anime-eye-logo anime-eye-${size} ${className}`}>
      <svg
        viewBox="0 0 120 70"
        width={dims.width}
        height={dims.height}
        className="anime-eye-svg"
        aria-hidden="true"
      >
        <defs>
          {/* Sharp Itachi-style anime eye aperture (no hair, no skin) */}
          <clipPath id={clipId}>
            <path d="M 10 24 C 24 12, 48 9, 76 14 C 94 18, 106 32, 110 47 C 98 51, 78 55, 55 54 C 34 53, 18 46, 12 37 C 9 32, 8 27, 10 24 Z" />
          </clipPath>
          <linearGradient id={shadowId} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stopColor="rgba(18, 18, 22, 0.34)" />
            <stop offset="38%" stopColor="rgba(18, 18, 22, 0.08)" />
            <stop offset="100%" stopColor="rgba(18, 18, 22, 0)" />
          </linearGradient>
        </defs>

        {/* Sclera + subtle inner tear duct + clipped upper-lid shadow */}
        <g clipPath={`url(#${clipId})`}>
          <rect x="0" y="0" width="120" height="70" fill="#f7f7f9" />
          {/* Tiny soft inner tear duct on right corner */}
          <path d="M 103 41 C 107 43, 110 45, 111 48 C 106 49, 102 48, 100 45 Z" fill="#e6a6b0" />
          {/* Subtle grey upper sclera shading */}
          <rect x="0" y="0" width="120" height="36" fill={`url(#${shadowId})`} />
        </g>

        {/* Bold anime upper eyelid + sharp outer corner lashes */}
        <path
          d="M 2 18 C 8 20, 12 22, 15 21 C 28 11, 52 8, 79 13 C 96 17, 107 30, 111 47"
          fill="none"
          stroke="#0a0a0d"
          strokeWidth="5.4"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        {/* Upper lash flicks (outer left) */}
        <path
          d="M 16 20 C 10 15, 5 12, 1 11 M 23 16 C 18 11, 14 8, 10 7"
          fill="none"
          stroke="#0a0a0d"
          strokeWidth="3.2"
          strokeLinecap="round"
        />

        {/* Lower eyelid + crisp bottom-left corner lash */}
        <path
          d="M 110 47 C 98 52, 77 56, 54 55 C 33 54, 17 47, 12 37"
          fill="none"
          stroke="#0a0a0d"
          strokeWidth="3.2"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        <path
          d="M 22 48 C 17 52, 13 55, 9 57"
          fill="none"
          stroke="#0a0a0d"
          strokeWidth="2.5"
          strokeLinecap="round"
        />
      </svg>

      {/* Real circular OVERRIDE logo positioned as the iris inside the eye */}
      <span className="anime-eye-iris-mask">
        <img
          ref={imgRef}
          src="/logo.png"
          className={`anime-eye-iris ${size === 'auth' ? 'auth-brand-logo' : 'brand-logo'}`}
          alt=""
          width={dims.irisSize}
          height={dims.irisSize}
          aria-hidden="true"
        />
      </span>
    </span>
  );
}
