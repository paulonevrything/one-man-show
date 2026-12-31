// Each guide has a distinct operator task. Keep examples aligned with README.md.
export const guides = [
  {
    slug: "control-multiple-presentation-apps",
    title: "Control multiple presentation apps from one tablet",
    description:
      "Put EasyWorship, FreeShow and vMix on one control screen, even when they run on different PCs. Set up a shared dashboard and test each connection.",
    steps: [
      [
        "What can I control from one screen?",
        "One Man Show gives each connected app its own panel. You can advance a song in EasyWorship, send a Bible verse from FreeShow and cut to a camera in vMix without switching browser tabs. Each tap goes to the selected app. Advancing one deck leaves the other deck in place.",
      ],
      [
        "Connect apps on different computers",
        "Run the Windows bridge on one PC. Open the presentation apps on their host computers and enable their remote controls. In the tray, enter the addresses for your private network. In this example, vMix runs on the bridge PC and the two presentation apps run on separate machines. Replace the example addresses before applying.",
        '{"vmix":{"host":"127.0.0.1","port":8099},"easy":{"host":"192.168.1.11"},"free":{"host":"192.168.1.12","port":5505}}',
      ],
      [
        "Check each connection",
        "Choose Apply and restart bridge. Any configured endpoint enables live mode for the entire dashboard. Rehearse away from a live audience. Open Connections, approve the EasyWorship remote if prompted and check the status of each app. If one app is offline, use its Reconnect button.",
      ],
      [
        "Keep the right controls in reach",
        "Choose Edit dashboard. Move your two presentation panels into the first positions, place vMix third and select the three-panel layout. Save as a new profile. Try advancing a slide in each app separately. Use your existing video routing to choose which presentation reaches the audience.",
      ],
      [
        "Can I control PowerPoint or ProPresenter directly?",
        "The current presentation controls are for EasyWorship and FreeShow. If you need another app, request an integration and include the controls you use during a show.",
      ],
    ],
  },
  {
    slug: "church-livestream-slides",
    title: "Run church slides and a livestream with one volunteer",
    description:
      "Rehearse a service with song lyrics, Bible verses and live camera changes. Build a Sunday layout for one operator and practice a tablet handover.",
    steps: [
      [
        "Prepare a service profile",
        "Load the service schedule in EasyWorship and prepare scripture in FreeShow. Confirm that your intended slide feeds and cameras are already available in vMix. A dashboard button controls its source app. The video mix determines what the stream sees.",
      ],
      [
        "Rehearse three common cues",
        "Start with the browser simulator. Advance a lyric in EasyWorship, preview a camera in vMix and cut to it, then move to the next item in FreeShow. Repeat on isolated equipment with a private stream destination before a service.",
      ],
      [
        "Make the dashboard volunteer-friendly",
        "In Edit dashboard, put the most frequently used panel first. Rename camera inputs for their shots, such as Pulpit and Wide. Choose preview-first switching and save the layout as Sunday Service. Ask a second volunteer to open the saved profile and find the first cue.",
      ],
      [
        "Practice a handover",
        "Connect the primary tablet first. Open the saved profile on the standby tablet and confirm that it is read-only. At a planned break, tap Take control on the standby and confirm. The previous operator loses control immediately. Practice handing it back before going live.",
      ],
    ],
  },
  {
    slug: "easyworship-remote",
    title: "Control EasyWorship slides from a tablet",
    description:
      "Enable the EasyWorship remote, approve One Man Show and move between slides and schedule items while keeping vMix camera controls in view.",
    steps: [
      [
        "Enable remote access",
        "Use EasyWorship 7.3 or later with remote control enabled. Start EasyWorship and open a schedule. If it runs on the Windows bridge PC, use the local host configuration below. The bridge looks for the local listening port when it connects.",
        '{"easy":{"host":"127.0.0.1"}}',
      ],
      [
        "Approve the connection",
        "For a different PC, use its network address. If discovery fails, specify the remote TCP port as well. Restart the bridge during rehearsal, check the Remote menu in EasyWorship and approve the request. Use Reconnect in Connections after a failed attempt.",
      ],
      [
        "Check the next cue",
        "Try Next slide within a song, then Next item to move through the schedule. Look for the presentation name, position and available slide text. An image-only slide may have no text to show. Check the presentation output before assuming the remote has stopped responding.",
      ],
    ],
  },
  {
    slug: "freeshow-remote",
    title: "Control FreeShow lyrics and scripture from a tablet",
    description:
      "Connect the FreeShow API, move through worship slides and test Bible references and microphone listening alongside other production controls.",
    steps: [
      [
        "Start FreeShow and enable its API",
        "Check the port in FreeShow. The usual port is 5505. This example assumes FreeShow and the bridge share a PC. Substitute the FreeShow host address if it runs elsewhere.",
        '{"free":{"host":"127.0.0.1","port":5505}}',
      ],
      [
        "Test a slide and a reference",
        "Restart the bridge and check Connections. During rehearsal, advance a slide and then a schedule item. Sending a scripture reference takes it live, so check the intended output and Bible selection before using it during a service.",
      ],
      [
        "Set up listening on the presentation PC",
        "Configure Smart speech recognition, microphone input, Bible and automatic scripture detection inside FreeShow. The remote can control listening when FreeShow exposes the command. It cannot enable automatic Bible detection independently. If listening status is unavailable, use the explicit Listen or Stop mic actions.",
      ],
    ],
  },
  {
    slug: "vmix-tablet-control",
    title: "Switch vMix cameras and presentation slides from one tablet",
    description:
      "Set up the vMix TCP connection, preview a shot, cut or fade to it and check recording and streaming from the same dashboard as your slides.",
    steps: [
      [
        "Enable the vMix TCP API",
        "Start vMix and load your production. For input thumbnails, run the bridge on the vMix PC and use the local address below. Check that the port matches the vMix settings.",
        '{"vmix":{"host":"127.0.0.1","port":8099}}',
      ],
      [
        "Choose how to switch",
        "Use Direct for a one-tap switch. For a rehearsal with a second check, change to preview-first mode, select an input and verify the preview tally. Cut switches immediately. Auto uses a fade in vMix. Check program against the actual vMix output.",
      ],
      [
        "Verify recording and streaming",
        "Use a disposable recording and private stream destination. Test the start and stop controls and verify the resulting file or stream in vMix. Keep your slide panel beside the switcher for the next cue.",
      ],
      [
        "Why are thumbnails behind the program feed?",
        "The local bridge requests silent snapshots. More visible inputs can lower the refresh rate. Use the thumbnails to identify shots and use your production monitor for timing. Check vMix folder permissions if local snapshots are missing.",
      ],
    ],
  },
  {
    slug: "offline-tablet-remote",
    title: "Control presentation PCs over Wi-Fi without internet",
    description:
      "Pair an iPad or Android tablet to a local Windows bridge, troubleshoot Wi-Fi access and prepare a second controller for a live show.",
    steps: [
      [
        "Choose a private network",
        "Connect the PCs and tablet to a trusted LAN. Guest Wi-Fi often isolates clients. Use a stable address for the bridge and allow TCP 8443 only on the intended private interface. Keep device APIs off the public internet. The control network can work offline. A public livestream still needs an internet connection.",
      ],
      [
        "Trust the correct bridge",
        "Select the PC’s LAN address in the tray and restart. Use Show certificate folder. Transfer only OneManShow.cer by a trusted method and compare the fingerprint with the original. Install it only on tablets you administer. A trusted certificate authority can authenticate other sites. Follow the setup manual for your tablet and remove trust when retiring the bridge.",
      ],
      [
        "Pair and test",
        "Scan the tray QR code or use its HTTPS address. Enter the tablet name and six-digit code. Request a new code if it expires. If the page is unreachable, check network isolation and the displayed address. If a second tablet can see the show but cannot switch, the first tablet still has control.",
      ],
      [
        "When do I need the Windows app?",
        "The downloadable HTML simulator works offline with sample data. For live control the tablet browser needs a reachable Windows bridge. Hosting the public download website does not connect visitors to your equipment.",
      ],
    ],
  },
];
