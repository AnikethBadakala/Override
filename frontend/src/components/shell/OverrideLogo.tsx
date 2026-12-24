interface OverrideLogoProps {
  size?: number;
}

/**
 * OVERRIDE geometric brand mark:
 * A sleek dark emblem housing a compact fiery crimson-orange iris with a bold,
 * glowing gold-white three-arm curved vortex overflowing beyond the iris edge.
 */
export function OverrideLogo({ size = 34 }: OverrideLogoProps) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 40 40"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className="override-logo-svg"
      aria-hidden="true"
    >
      <defs>
        <radialGradient id="ovr-iris-bg" cx="50%" cy="54%" r="60%">
          <stop offset="0%" stopColor="#FFE169" />
          <stop offset="45%" stopColor="#FF7A18" />
          <stop offset="84%" stopColor="#D62828" />
          <stop offset="100%" stopColor="#6E1114" />
        </radialGradient>
        <radialGradient id="ovr-core-glow" cx="50%" cy="50%" r="50%">
          <stop offset="0%" stopColor="#FFFDF2" />
          <stop offset="55%" stopColor="#FFE169" stopOpacity="0.8" />
          <stop offset="100%" stopColor="#FF9F1C" stopOpacity="0" />
        </radialGradient>
      </defs>

      <rect width="40" height="40" rx="11" fill="#181B1F" />
      <rect
        x="0.75"
        y="0.75"
        width="38.5"
        height="38.5"
        rx="10.25"
        stroke="#363C44"
        strokeWidth="1.5"
      />

      {/* Compact fiery vertical iris oval */}
      <ellipse cx="20" cy="20" rx="7.8" ry="11.2" fill="url(#ovr-iris-bg)" />
      <ellipse cx="20" cy="20" rx="7.8" ry="11.2" stroke="#111316" strokeWidth="1.3" />

      {/* Warm golden aura overflowing behind the blades */}
      <circle cx="20" cy="20" r="11" fill="url(#ovr-core-glow)" opacity="0.6" />

      {/* Thick bold 3-arm curved vortex overflowing beyond the iris */}
      <g transform="translate(20 20)">
        <path
          d="M 1.4,-1.8 C 5.8,-6.2 4.8,-11.8 -3.6,-15.2 C 0.2,-10.8 0.4,-6.4 -3.2,-1.6 Z"
          fill="#FFF8D6"
          stroke="#FFE169"
          strokeWidth="0.9"
          strokeLinejoin="round"
        />
        <path
          d="M 1.4,-1.8 C 5.8,-6.2 4.8,-11.8 -3.6,-15.2 C 0.2,-10.8 0.4,-6.4 -3.2,-1.6 Z"
          fill="#FFF8D6"
          stroke="#FFE169"
          strokeWidth="0.9"
          strokeLinejoin="round"
          transform="rotate(120)"
        />
        <path
          d="M 1.4,-1.8 C 5.8,-6.2 4.8,-11.8 -3.6,-15.2 C 0.2,-10.8 0.4,-6.4 -3.2,-1.6 Z"
          fill="#FFF8D6"
          stroke="#FFE169"
          strokeWidth="0.9"
          strokeLinejoin="round"
          transform="rotate(240)"
        />
        <circle cx="0" cy="0" r="4.3" fill="#FFFDF2" stroke="#FFE169" strokeWidth="0.8" />
      </g>
    </svg>
  );
}
