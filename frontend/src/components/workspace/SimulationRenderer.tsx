import { AlertTriangle } from 'lucide-react';
import type { SimulationBlockData } from '../../types/lesson';
import { CapPartitionSimulation } from './CapPartitionSimulation';

interface SimulationRendererProps {
  block: SimulationBlockData;
}

export function SimulationRenderer({ block }: SimulationRendererProps) {
  if (block.component === 'cap-partition-v1') {
    return (
      <CapPartitionSimulation
        initialValue={block.config.initialValue}
        updatedValue={block.config.updatedValue}
      />
    );
  }

  return (
    <div className="unsupported-block" role="alert">
      <AlertTriangle size={16} />
      <span>
        Unsupported simulation component: <code>{block.component}</code>. Only trusted React
        simulation components are rendered.
      </span>
    </div>
  );
}
