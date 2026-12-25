import { useEffect, useRef } from 'react';

interface FlameParticle {
  x: number;
  y: number;
  vx: number;
  vy: number;
  life: number;
  maxLife: number;
  size: number;
  hue: number;
  lightness: number;
  wobbleAmp: number;
  wobbleFreq: number;
  wobbleOffset: number;
  kind: 'flame' | 'ember' | 'wisp';
}

function rand(min: number, max: number): number {
  return min + Math.random() * (max - min);
}

export function FlameCanvas({ active }: { active: boolean }) {
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    if (!active) return;
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    let width = window.innerWidth;
    let height = window.innerHeight;
    const dpr = Math.min(window.devicePixelRatio || 1, 1.75);

    const resize = () => {
      width = window.innerWidth;
      height = window.innerHeight;
      canvas.width = Math.floor(width * dpr);
      canvas.height = Math.floor(height * dpr);
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    };

    resize();
    window.addEventListener('resize', resize);

    const particles: FlameParticle[] = [];
    const startTime = performance.now();
    let lastTime = startTime;
    let rafId = 0;

    const spawnBurst = (intensity: number, dt: number) => {
      const cx = width / 2;
      const cy = height / 2;
      const maxRadius = Math.hypot(width, height) * 0.52;
      const targetSpawn = Math.round((8 + intensity * 24) * (dt / 16.67));

      for (let i = 0; i < Math.min(targetSpawn, 38); i++) {
        const roll = Math.random();
        const isEmber = roll > 0.7;
        const isWisp = !isEmber && roll > 0.45;

        // Spawn exclusively from the spinning center logo vortex and spiral outward
        const angle = rand(0, Math.PI * 2);
        const ringR = rand(48, 72 + intensity * 56);
        const x = cx + Math.cos(angle) * ringR;
        const y = cy + Math.sin(angle) * ringR;

        // Spiral outward + upward like sleek chakra flames
        const outwardSpeed = rand(0.7, 2.4 + intensity * 4.2);
        const swirlSpeed = rand(1.0, 2.5 + intensity * 2.2);
        const vx = Math.cos(angle) * outwardSpeed - Math.sin(angle) * swirlSpeed;
        const vy = Math.sin(angle) * outwardSpeed + Math.cos(angle) * swirlSpeed - rand(0.6, 2.4);

        // Keep particle count bounded for smooth performance
        if (particles.length > 220) {
          particles.shift();
        }

        const radiusFactor = Math.min(1, Math.hypot(x - cx, y - cy) / maxRadius);
        const hue = isEmber ? rand(32, 54) : isWisp ? rand(10, 28) : rand(4, 38) - radiusFactor * 4;

        particles.push({
          x,
          y,
          vx,
          vy,
          life: 0,
          maxLife: isEmber ? rand(600, 1250) : isWisp ? rand(420, 820) : rand(360, 700),
          size: isEmber
            ? rand(1.8, 4.0)
            : isWisp
              ? rand(14, 28 + intensity * 26)
              : rand(10, 22 + intensity * 20),
          hue: Math.max(0, hue),
          lightness: isEmber ? rand(65, 82) : isWisp ? rand(44, 56) : rand(48, 62),
          wobbleAmp: rand(0.35, isEmber ? 1.8 : 1.0),
          wobbleFreq: rand(0.004, 0.012),
          wobbleOffset: rand(0, Math.PI * 2),
          kind: isEmber ? 'ember' : isWisp ? 'wisp' : 'flame',
        });
      }
    };

    const draw = (now: number) => {
      const dt = Math.min(48, Math.max(8, now - lastTime));
      lastTime = now;
      const elapsed = now - startTime;

      // Ramps smoothly from 0.15 -> 1.0 over ~1.4 seconds so flames visibly expand and engulf the page
      const intensity = Math.min(1, 0.15 + (elapsed / 1400) * 0.85);

      ctx.clearRect(0, 0, width, height);

      // Subtle expanding ambient fire wash radiating from the logo, fading cleanly to 0 at edges
      const washRadius = Math.max(width, height) * (0.28 + intensity * 0.44);
      const wash = ctx.createRadialGradient(width / 2, height / 2, 20, width / 2, height / 2, washRadius);
      wash.addColorStop(0, `rgba(255, 130, 30, ${0.14 + intensity * 0.22})`);
      wash.addColorStop(0.55, `rgba(220, 38, 38, ${0.06 + intensity * 0.14})`);
      wash.addColorStop(1, 'rgba(180, 28, 12, 0)');
      ctx.globalCompositeOperation = 'source-over';
      ctx.fillStyle = wash;
      ctx.fillRect(0, 0, width, height);

      spawnBurst(intensity, dt);

      ctx.globalCompositeOperation = 'lighter';

      for (let i = particles.length - 1; i >= 0; i--) {
        const p = particles[i];
        p.life += dt;
        if (p.life >= p.maxLife) {
          particles.splice(i, 1);
          continue;
        }

        const t = p.life / p.maxLife;
        const step = dt / 16.67;

        p.x += (p.vx + Math.sin(now * p.wobbleFreq + p.wobbleOffset) * p.wobbleAmp) * step;
        p.y += p.vy * step;
        p.vy -= (p.kind === 'ember' ? 0.03 : 0.065) * step;
        p.vx *= 0.992;

        const alpha = (1 - t) * (t < 0.15 ? t / 0.15 : 1);

        if (p.kind === 'ember') {
          ctx.fillStyle = `hsla(${p.hue}, 100%, ${p.lightness}%, ${alpha * 0.95})`;
          ctx.beginPath();
          ctx.arc(p.x, p.y, p.size * (1 - t * 0.45), 0, Math.PI * 2);
          ctx.fill();
        } else {
          const drawSize = p.size * (p.kind === 'wisp' ? 0.85 + t * 0.65 : 0.95 - t * 0.38);
          const grad = ctx.createRadialGradient(p.x, p.y, 0, p.x, p.y, drawSize);
          const peakAlpha = (p.kind === 'wisp' ? 0.18 : 0.3) * alpha * (0.65 + intensity * 0.35);
          grad.addColorStop(0, `hsla(${Math.min(55, p.hue + 18)}, 100%, ${Math.min(82, p.lightness + 18)}%, ${peakAlpha})`);
          grad.addColorStop(0.45, `hsla(${p.hue}, 98%, ${p.lightness}%, ${peakAlpha * 0.62})`);
          grad.addColorStop(1, `hsla(${Math.max(0, p.hue - 10)}, 90%, 30%, 0)`);
          ctx.fillStyle = grad;
          ctx.beginPath();
          ctx.arc(p.x, p.y, drawSize, 0, Math.PI * 2);
          ctx.fill();
        }
      }

      rafId = window.requestAnimationFrame(draw);
    };

    rafId = window.requestAnimationFrame(draw);

    return () => {
      window.cancelAnimationFrame(rafId);
      window.removeEventListener('resize', resize);
    };
  }, [active]);

  return <canvas ref={canvasRef} className="refresh-flame-canvas" aria-hidden="true" />;
}
