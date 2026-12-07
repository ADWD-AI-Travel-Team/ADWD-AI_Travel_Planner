import { prototypeStates } from '../data/prototypeStates'

type BrandHeaderProps = {
  prototypeState: string
  onPrototypeStateChange: (state: string) => void
}

export function BrandHeader({ prototypeState, onPrototypeStateChange }: BrandHeaderProps) {
  return (
    <header className="topbar">
      <a className="brand" href="#" aria-label="AI Travel Planner home">
        <span className="brand-mark" aria-hidden="true">✈</span>
        <span className="brand-copy">
          <strong>AI Travel Planner</strong>
          <small>Ho Chi Minh City · Interface Prototype</small>
        </span>
      </a>
      <div className="topbar-actions">
        <a className="back-link" href="#public-places"><span aria-hidden="true">←</span> Back to public Places</a>
        <label className="prototype-control">
          <span>Prototype state:</span>
          <select value={prototypeState} onChange={(event) => onPrototypeStateChange(event.target.value)}>
            {prototypeStates.map((state) => <option key={state}>{state}</option>)}
          </select>
        </label>
      </div>
    </header>
  )
}
