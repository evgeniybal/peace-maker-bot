import { useEffect, useRef } from 'react'
import * as signalR from '@microsoft/signalr'

export function useSignalR(
  groupId: string,
  onEvent: (event: string, data?: unknown) => void
): { invoke: (method: string, ...args: unknown[]) => Promise<void> } {
  const onEventRef = useRef(onEvent)
  useEffect(() => { onEventRef.current = onEvent })
  const connRef = useRef<signalR.HubConnection | null>(null)

  useEffect(() => {
    let active = true
    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${import.meta.env.VITE_API_URL ?? 'http://localhost:5000'}/hubs/session`)
      .withAutomaticReconnect().build()

    connRef.current = conn

    conn.on('PartnerStatusChanged', d => onEventRef.current('PartnerStatusChanged', d))
    conn.on('SynthesisStarted', () => onEventRef.current('SynthesisStarted'))
    conn.on('ReportsReady', () => onEventRef.current('ReportsReady'))
    conn.on('SynthesisFailed', () => onEventRef.current('SynthesisFailed'))
    conn.on('JointSessionReady', () => onEventRef.current('JointSessionReady'))
    conn.on('JointMessage', d => onEventRef.current('JointMessage', d))
    conn.on('ParticipantDisconnected', () => onEventRef.current('ParticipantDisconnected'))
    conn.on('ParticipantReconnected', () => onEventRef.current('ParticipantReconnected'))
    conn.on('AgreementReached', d => onEventRef.current('AgreementReached', d))

    conn.start()
      .then(() => { if (active) return conn.invoke('JoinSession', groupId) })
      .catch(err => {
        console.error('SignalR connection failed:', err)
        onEventRef.current('ConnectionFailed')
      })

    return () => {
      active = false
      connRef.current = null
      conn.stop()
    }
  }, [groupId])

  return {
    invoke: async (method: string, ...args: unknown[]) => {
      const conn = connRef.current
      if (conn?.state === signalR.HubConnectionState.Connected) {
        await conn.invoke(method, ...args)
      }
    }
  }
}
