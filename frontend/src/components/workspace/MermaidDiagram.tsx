import { useEffect, useId, useState } from 'react';
import mermaid from 'mermaid';
import { Maximize2 } from 'lucide-react';
import { Modal } from '../shared/Modal';

let mermaidInitialized = false;

interface MermaidDiagramProps {
  diagram: string;
  description: string;
}

export function MermaidDiagram({ diagram, description }: MermaidDiagramProps) {
  const uniqueId = useId().replace(/:/g, '');
  const [svg, setSvg] = useState<string>('');
  const [error, setError] = useState<string | null>(null);
  const [expanded, setExpanded] = useState(false);

  useEffect(() => {
    let cancelled = false;
    if (!mermaidInitialized) {
      mermaid.initialize({
        startOnLoad: false,
        securityLevel: 'strict',
        theme: 'neutral',
      });
      mermaidInitialized = true;
    }

    const render = async () => {
      try {
        setError(null);
        const result = await mermaid.render(`m-${uniqueId}`, diagram);
        if (!cancelled) setSvg(result.svg);
      } catch (err) {
        if (!cancelled) {
          setError(err instanceof Error ? err.message : 'Unable to render Mermaid diagram.');
        }
      }
    };

    void render();
    return () => {
      cancelled = true;
    };
  }, [diagram, uniqueId]);

  return (
    <figure className="mermaid-card">
      <div className="mermaid-header">
        <figcaption>{description}</figcaption>
        {svg ? (
          <button
            type="button"
            className="btn btn-ghost btn-icon"
            onClick={() => setExpanded(true)}
            aria-label="Expand diagram"
            title="Expand diagram"
          >
            <Maximize2 size={15} />
          </button>
        ) : null}
      </div>

      {error ? (
        <p className="badge badge-danger">Diagram error: {error}</p>
      ) : svg ? (
        <div
          className="mermaid-canvas"
          dangerouslySetInnerHTML={{ __html: svg }}
        />
      ) : (
        <p className="stat-subtext">Rendering diagram...</p>
      )}

      <Modal open={expanded} title={description} onClose={() => setExpanded(false)}>
        <div
          className="mermaid-canvas expanded"
          dangerouslySetInnerHTML={{ __html: svg }}
        />
      </Modal>
    </figure>
  );
}
