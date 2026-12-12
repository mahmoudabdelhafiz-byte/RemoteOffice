import '@livekit/components-styles'
import { LiveKitRoom, RoomAudioRenderer, VideoConference } from '@livekit/components-react'
import { useRef, useState } from 'react'
import { useOffice } from '../../realtime/OfficeContext'

/** The active call, docked at the bottom of the screen; can grow to fill the floor. */
export function CallPanel() {
  const office = useOffice()
  const [expanded, setExpanded] = useState(true)
  const [problem, setProblem] = useState<string | null>(null)
  const wasConnected = useRef(false)
  const call = office.call
  if (!call) return null

  return (
    <section className={`call-panel${expanded ? ' is-expanded' : ''}`} aria-label={`Call in ${call.title}`}>
      <header className="call-head">
        <strong>{call.title}</strong>
        <div className="call-head-actions">
          <button className="btn btn-quiet" onClick={() => setExpanded((e) => !e)}>{expanded ? 'Shrink' : 'Expand'}</button>
          <button className="btn btn-leave" onClick={() => office.leaveCall()}>Leave call</button>
        </div>
      </header>
      {problem ? (
        <div className="call-problem" role="alert">
          <p>{problem}</p>
          <p>Check that the call server is running at {call.serverUrl}, then leave and join again.</p>
        </div>
      ) : (
        <LiveKitRoom
          key={call.callId}
          serverUrl={call.serverUrl}
          token={call.token}
          connect
          audio
          video={false}
          data-lk-theme="default"
          className="call-body"
          onConnected={() => (wasConnected.current = true)}
          // Leave the office call only after a real hang-up; a failed connect keeps the panel open with the reason.
          onDisconnected={() => wasConnected.current && void office.leaveCall()}
          onError={(e) => setProblem(`Couldn't connect the call: ${e.message}`)}
        >
          <VideoConference />
          <RoomAudioRenderer />
        </LiveKitRoom>
      )}
    </section>
  )
}
