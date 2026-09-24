import { InfoDialog } from './InfoDialog'

export function ReportIssueDialog({ onClose }: { onClose: () => void }) {
  return <InfoDialog closeLabel="Close report issue dialog" eyebrow="Report issue" summaryId="report-issue-summary" title="Found a bug or issue?" titleId="report-issue-title" onClose={onClose}>
    <p id="report-issue-summary">If you encounter incorrect data, a broken acquisition path, a UI problem, or any other issue, please open a GitHub issue so it can be tracked and fixed.</p>
    <div className="report-issue-actions">
      <a className="report-issue-link" href="https://github.com/CemBC/eft-unlock-path/issues/new" target="_blank" rel="noopener noreferrer">Open GitHub Issue</a>
      <button type="button" className="report-issue-close" onClick={onClose}>Close</button>
    </div>
  </InfoDialog>
}
