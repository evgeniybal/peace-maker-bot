import { useEffect, useRef } from 'react'
import * as signalR from '@microsoft/signalr'

export function useSignalR(groupId: string, onEvent: (event: string, data?: unknown) => void) {
  const onEventRef = useRef(onEvent)
  useEffect(() => { onEventRef.current = onEvent })

  useEffect(() => {
    let active = true
    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${import.meta.env.VITE_API_URL ?? 'http://localhost:5000'}/hubs/session`)
      .withAutomaticReconnect().build()

    conn.on('PartnerStatusChanged', d => onEventRef.current('PartnerStatusChanged', d))
    conn.on('SynthesisStarted', () => onEventRef.current('SynthesisStarted'))
    conn.on('ReportsReady', () => onEventRef.current('ReportsReady'))
    conn.on('SynthesisFailed', () => onEventRef.current('SynthesisFailed'))

    conn.start()
      .then(() => { if (active) return conn.invoke('JoinSession', groupId) })
      .catch(err => {
        console.error('SignalR connection failed:', err)
        onEventRef.current('ConnectionFailed')
      })

    return () => {
      active = false
      conn.stop()
    }
  }, [groupId])
}
