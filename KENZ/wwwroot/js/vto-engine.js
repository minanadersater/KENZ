/**
 * KENZ Virtual Try-On (VTO) Engine
 * Computer Vision Tracking (MediaPipe FaceMesh & Hands) + Three.js 3D PBR WebGL Rendering
 * Mobile-First, WebRTC Camera, Depth Occlusion, Snapshot Capture, 100% Client-Side Privacy.
 */

(() => {
  'use strict';

  // Global VTO State
  const state = {
    isOpen: false,
    mode: 'ar', // 'ar' or 'studio' (3D orbit)
    tryOnType: 'sunglasses', // sunglasses, earrings, necklace, ring, bracelet, watch
    modelUrl: '',
    productName: '',
    productPrice: '',
    productImage: '',
    scale: 1.0,
    offsetX: 0.0,
    offsetY: 0.0,
    offsetZ: 0.0,
    rotX: 0.0,
    rotY: 0.0,
    rotZ: 0.0,
    userScale: 1.0,
    cameraFacing: 'user', // 'user' or 'environment'
    stream: null,
    tracker: null,
    trackerType: null, // 'face' or 'hands'
    rafId: null,
    isTracking: false,
    threeLoaded: false,
    mediaPipeLoaded: false,
    scene: null,
    camera: null,
    renderer: null,
    itemGroup: null,
    itemLeftGroup: null,
    itemRightGroup: null,
    occluderGroup: null,
    orbitControls: null,
    customGltfLoaded: false,
    touchStartDist: 0,
    touchStartScale: 1.0,
    smoothedPos: { x: 0, y: 0, z: -10 },
    smoothedRot: { x: 0, y: 0, z: 0 },
    smoothedScale: 1.0
  };

  // DOM Elements cache
  let dom = {};

  function initDom() {
    dom = {
      modal: document.getElementById('vto-modal'),
      viewport: document.getElementById('vto-viewport'),
      video: document.getElementById('vto-video'),
      canvas: document.getElementById('vto-canvas'),
      status: document.getElementById('vto-status'),
      statusText: document.getElementById('vto-status-text'),
      fallbackNotice: document.getElementById('vto-fallback-notice'),
      title: document.getElementById('vto-title'),
      price: document.getElementById('vto-price'),
      switchCam: document.getElementById('vto-switch-cam'),
      toggle3D: document.getElementById('vto-toggle-3d'),
      closeBtn: document.getElementById('vto-close'),
      scaleSlider: document.getElementById('vto-scale-slider'),
      resetCal: document.getElementById('vto-reset-cal'),
      snapshotBtn: document.getElementById('vto-snapshot'),
      addBagBtn: document.getElementById('vto-add-bag'),
      retryCamBtn: document.getElementById('vto-retry-cam'),
      snapshotOverlay: document.getElementById('vto-snapshot-overlay'),
      snapshotImg: document.getElementById('vto-snapshot-img'),
      downloadPhoto: document.getElementById('vto-download-photo'),
      dismissPhoto: document.getElementById('vto-dismiss-photo')
    };
  }

  // --- Dynamic Script Loader ---
  function loadScript(url) {
    return new Promise((resolve, reject) => {
      const existing = document.querySelector(`script[src="${url}"]`);
      if (existing) {
        if (existing.dataset.loaded === 'true') return resolve();
        existing.addEventListener('load', () => resolve());
        existing.addEventListener('error', () => reject(new Error(`Failed to load ${url}`)));
        return;
      }
      const s = document.createElement('script');
      s.src = url;
      s.crossOrigin = 'anonymous';
      s.onload = () => { s.dataset.loaded = 'true'; resolve(); };
      s.onerror = () => reject(new Error(`Failed to load script: ${url}`));
      document.head.appendChild(s);
    });
  }

  async function ensureDependencies() {
    // 1. Three.js and GLTFLoader
    if (!window.THREE) {
      updateStatus('Loading 3D graphics engine…');
      await loadScript('https://cdnjs.cloudflare.com/ajax/libs/three.js/r128/three.min.js');
    }
    if (!THREE.GLTFLoader) {
      await loadScript('https://cdn.jsdelivr.net/npm/three@0.128.0/examples/js/loaders/GLTFLoader.js');
    }
    if (!THREE.OrbitControls) {
      await loadScript('https://cdn.jsdelivr.net/npm/three@0.128.0/examples/js/controls/OrbitControls.js');
    }
    state.threeLoaded = true;

    // 2. MediaPipe tracker based on category
    const isFace = ['sunglasses', 'earrings', 'necklace'].includes(state.tryOnType);
    if (isFace) {
      if (!window.FaceMesh) {
        updateStatus('Loading AI Face Tracker…');
        await loadScript('https://cdn.jsdelivr.net/npm/@mediapipe/face_mesh/face_mesh.js');
      }
      state.trackerType = 'face';
    } else {
      if (!window.Hands) {
        updateStatus('Loading AI Hand Tracker…');
        await loadScript('https://cdn.jsdelivr.net/npm/@mediapipe/hands/hands.js');
      }
      state.trackerType = 'hands';
    }
    state.mediaPipeLoaded = true;
  }

  function updateStatus(text, isSpinning = true) {
    if (!dom.status || !dom.statusText) return;
    dom.status.hidden = false;
    dom.status.style.display = 'flex';
    dom.statusText.textContent = text;
    const spinner = dom.status.querySelector('.vto-spinner');
    if (spinner) spinner.style.display = isSpinning ? 'inline-block' : 'none';
  }

  function hideStatus() {
    if (dom.status) {
      dom.status.hidden = true;
      dom.status.style.display = 'none';
    }
  }

  // --- WebRTC Camera Management ---
  async function startCamera() {
    if (state.stream) stopCamera();
    updateStatus('Connecting to camera…');

    const isMobile = /Android|iPhone|iPad|iPod/i.test(navigator.userAgent);
    const constraints = {
      audio: false,
      video: {
        facingMode: state.cameraFacing,
        width: isMobile ? { ideal: 1280 } : { ideal: 1280 },
        height: isMobile ? { ideal: 720 } : { ideal: 720 }
      }
    };

    try {
      const stream = await navigator.mediaDevices.getUserMedia(constraints);
      state.stream = stream;
      dom.video.srcObject = stream;
      await new Promise((res) => {
        dom.video.onloadedmetadata = () => {
          dom.video.play().then(res).catch(res);
        };
      });
      dom.fallbackNotice.hidden = true;
      dom.video.style.opacity = '1';
      onResize();
      initTracking();
    } catch (err) {
      console.warn('Camera access issue:', err);
      showFallbackStudio(err.message || 'Camera access not permitted');
    }
  }

  function stopCamera() {
    if (state.stream) {
      state.stream.getTracks().forEach(t => t.stop());
      state.stream = null;
    }
    if (dom.video) dom.video.srcObject = null;
    state.isTracking = false;
  }

  function showFallbackStudio(reason) {
    updateStatus('Interactive 3D Studio Mode', false);
    dom.fallbackNotice.hidden = false;
    dom.video.style.opacity = '0';
    setStudioMode(true);
    setTimeout(hideStatus, 3200);
  }

  // --- Three.js Scene Setup ---
  function initThree() {
    const width = dom.viewport.clientWidth || window.innerWidth;
    const height = dom.viewport.clientHeight || window.innerHeight;

    state.scene = new THREE.Scene();
    state.camera = new THREE.PerspectiveCamera(45, width / height, 0.1, 100);
    state.camera.position.set(0, 0, 5);

    state.renderer = new THREE.WebGLRenderer({
      canvas: dom.canvas,
      alpha: true,
      antialias: true,
      preserveDrawingBuffer: true,
      powerPreference: 'high-performance'
    });
    state.renderer.setSize(width, height);
    state.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    state.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    state.renderer.toneMappingExposure = 1.15;

    // Lighting setup for realistic metals & jewelry PBR reflections
    const ambientLight = new THREE.AmbientLight(0xffffff, 1.2);
    state.scene.add(ambientLight);

    const keyLight = new THREE.DirectionalLight(0xfff6ea, 2.2);
    keyLight.position.set(3, 5, 4);
    state.scene.add(keyLight);

    const fillLight = new THREE.DirectionalLight(0xdaf0ff, 1.3);
    fillLight.position.set(-3, -1, 3);
    state.scene.add(fillLight);

    const rimLight = new THREE.DirectionalLight(0xfff8ee, 1.5);
    rimLight.position.set(0, -4, -3);
    state.scene.add(rimLight);

    // Procedural Cube Map / PMREM for metallic reflection highlights
    createEnvLighting();

    // Group for 3D jewelry
    state.itemGroup = new THREE.Group();
    state.scene.add(state.itemGroup);

    // Left/Right split group (e.g. for dual earrings)
    state.itemLeftGroup = new THREE.Group();
    state.itemRightGroup = new THREE.Group();
    state.scene.add(state.itemLeftGroup);
    state.scene.add(state.itemRightGroup);

    // Occluder group for depth masking
    state.occluderGroup = new THREE.Group();
    state.scene.add(state.occluderGroup);
    setupOccluders();

    // OrbitControls for 3D inspection mode
    state.orbitControls = new THREE.OrbitControls(state.camera, dom.canvas);
    state.orbitControls.enableDamping = true;
    state.orbitControls.dampingFactor = 0.05;
    state.orbitControls.enabled = false; // enabled only in studio mode
  }

  function createEnvLighting() {
    // Generate a subtle studio HDR-like gradient texture to feed metallic reflection
    const canvas = document.createElement('canvas');
    canvas.width = 256;
    canvas.height = 256;
    const ctx = canvas.getContext('2d');
    const grad = ctx.createLinearGradient(0, 0, 256, 256);
    grad.addColorStop(0, '#ffffff');
    grad.addColorStop(0.3, '#d7cbb6');
    grad.addColorStop(0.7, '#6c655b');
    grad.addColorStop(1, '#25221d');
    ctx.fillStyle = grad;
    ctx.fillRect(0, 0, 256, 256);

    const texture = new THREE.CanvasTexture(canvas);
    texture.mapping = THREE.EquirectangularReflectionMapping;
    state.scene.environment = texture;
  }

  // --- Depth Occlusion System ---
  function setupOccluders() {
    state.occluderGroup.clear();

    // Invisible depth mask material (renders to depth buffer, invisible in color buffer)
    const occluderMat = new THREE.MeshBasicMaterial({
      color: 0x000000,
      colorWrite: false,
      depthWrite: true
    });

    if (state.tryOnType === 'sunglasses' || state.tryOnType === 'earrings') {
      // Head occluder: rounded sphere/egg hiding the far temple and ear
      const headGeo = new THREE.SphereGeometry(0.85, 24, 24);
      headGeo.scale(1, 1.25, 1.05);
      const headMesh = new THREE.Mesh(headGeo, occluderMat);
      headMesh.position.set(0, 0, -0.35);
      headMesh.renderOrder = 0;
      state.occluderGroup.add(headMesh);
    } else if (state.tryOnType === 'necklace') {
      // Neck occluder: cylinder hiding the back loop of the chain
      const neckGeo = new THREE.CylinderGeometry(0.55, 0.65, 1.4, 32);
      const neckMesh = new THREE.Mesh(neckGeo, occluderMat);
      neckMesh.position.set(0, -0.7, -0.2);
      neckMesh.renderOrder = 0;
      state.occluderGroup.add(neckMesh);
    } else if (state.tryOnType === 'watch' || state.tryOnType === 'bracelet') {
      // Wrist occluder: cylinder masking the backside of the strap
      const wristGeo = new THREE.CylinderGeometry(0.38, 0.42, 1.8, 32);
      const wristMesh = new THREE.Mesh(wristGeo, occluderMat);
      wristMesh.rotation.z = Math.PI / 2;
      wristMesh.renderOrder = 0;
      state.occluderGroup.add(wristMesh);
    } else if (state.tryOnType === 'ring') {
      // Finger occluder: cylinder masking backside of ring band
      const fingerGeo = new THREE.CylinderGeometry(0.12, 0.12, 1.2, 24);
      const fingerMesh = new THREE.Mesh(fingerGeo, occluderMat);
      fingerMesh.renderOrder = 0;
      state.occluderGroup.add(fingerMesh);
    }
  }

  // --- 3D Model Loading & Procedural PBR Generators ---
  async function loadProductModel() {
    state.itemGroup.clear();
    state.itemLeftGroup.clear();
    state.itemRightGroup.clear();
    state.customGltfLoaded = false;

    // Check if custom GLB URL is specified
    if (state.modelUrl && state.modelUrl.trim().length > 0) {
      updateStatus('Loading 3D jewelry piece…');
      try {
        const loader = new THREE.GLTFLoader();
        const gltf = await new Promise((resolve, reject) => {
          loader.load(state.modelUrl, resolve, undefined, reject);
        });

        const model = gltf.scene || gltf.scenes[0];
        // Normalize model bounding box
        const bbox = new THREE.Box3().setFromObject(model);
        const size = bbox.getSize(new THREE.Vector3());
        const maxDim = Math.max(size.x, size.y, size.z);
        if (maxDim > 0) {
          const s = 1.0 / maxDim;
          model.scale.set(s, s, s);
        }
        model.traverse((child) => {
          if (child.isMesh) {
            child.renderOrder = 1;
            if (child.material) {
              child.material.depthWrite = true;
              child.material.roughness = child.material.roughness ?? 0.25;
              child.material.metalness = child.material.metalness ?? 0.85;
            }
          }
        });

        if (state.tryOnType === 'earrings') {
          const modelLeft = model.clone();
          const modelRight = model.clone();
          modelRight.scale.x *= -1; // Mirror right earring
          state.itemLeftGroup.add(modelLeft);
          state.itemRightGroup.add(modelRight);
        } else {
          state.itemGroup.add(model);
        }
        state.customGltfLoaded = true;
        hideStatus();
        return;
      } catch (err) {
        console.warn('Could not load custom GLB; generating high-fidelity procedural PBR model', err);
      }
    }

    // High-fidelity procedural PBR generation matching KENZ categories
    generateProceduralModel(state.tryOnType);
    hideStatus();
  }

  function generateProceduralModel(type) {
    const goldMat = new THREE.MeshStandardMaterial({
      color: 0xf5d372,
      metalness: 0.95,
      roughness: 0.18,
      envMapIntensity: 1.8
    });

    const silverMat = new THREE.MeshStandardMaterial({
      color: 0xefefef,
      metalness: 0.98,
      roughness: 0.12,
      envMapIntensity: 2.0
    });

    const brushedSteelMat = new THREE.MeshStandardMaterial({
      color: 0xc8c6c2,
      metalness: 0.88,
      roughness: 0.38,
      envMapIntensity: 1.4
    });

    const pearlMat = new THREE.MeshPhysicalMaterial({
      color: 0xfffaf2,
      roughness: 0.15,
      metalness: 0.05,
      clearcoat: 1.0,
      clearcoatRoughness: 0.1,
      sheen: 1.0,
      sheenColor: 0xffd9df,
      envMapIntensity: 1.2
    });

    switch (type) {
      case 'sunglasses': {
        const frameMat = new THREE.MeshStandardMaterial({
          color: 0x1f1c18,
          roughness: 0.22,
          metalness: 0.15
        });
        const lensMat = new THREE.MeshPhysicalMaterial({
          color: 0x1a231d,
          roughness: 0.05,
          metalness: 0.35,
          transmission: 0.72,
          opacity: 0.88,
          transparent: true,
          clearcoat: 1.0
        });

        const group = new THREE.Group();
        // Left & Right Lenses (soft rounded squares)
        const lensGeo = new THREE.CylinderGeometry(0.38, 0.38, 0.02, 32);
        lensGeo.rotateX(Math.PI / 2);
        const leftLens = new THREE.Mesh(lensGeo, lensMat);
        leftLens.position.set(-0.46, 0, 0);
        leftLens.scale.set(1.1, 0.9, 1);
        group.add(leftLens);

        const rightLens = new THREE.Mesh(lensGeo, lensMat);
        rightLens.position.set(0.46, 0, 0);
        rightLens.scale.set(1.1, 0.9, 1);
        group.add(rightLens);

        // Frame Rim
        const rimGeo = new THREE.TorusGeometry(0.44, 0.045, 16, 32);
        const leftRim = new THREE.Mesh(rimGeo, frameMat);
        leftRim.position.set(-0.46, 0, 0);
        leftRim.scale.set(1.05, 0.88, 1);
        group.add(leftRim);

        const rightRim = new THREE.Mesh(rimGeo, frameMat);
        rightRim.position.set(0.46, 0, 0);
        rightRim.scale.set(1.05, 0.88, 1);
        group.add(rightRim);

        // Bridge & Brow Bar
        const bridgeGeo = new THREE.CylinderGeometry(0.025, 0.025, 0.25, 16);
        bridgeGeo.rotateZ(Math.PI / 2);
        const bridge = new THREE.Mesh(bridgeGeo, goldMat);
        bridge.position.set(0, 0.08, 0.02);
        group.add(bridge);

        const browGeo = new THREE.CylinderGeometry(0.02, 0.02, 1.15, 16);
        browGeo.rotateZ(Math.PI / 2);
        const brow = new THREE.Mesh(browGeo, goldMat);
        brow.position.set(0, 0.34, 0.02);
        group.add(brow);

        // Temples (Left and Right)
        const templeGeo = new THREE.CylinderGeometry(0.02, 0.02, 1.25, 16);
        templeGeo.rotateX(Math.PI / 2);
        const leftTemple = new THREE.Mesh(templeGeo, frameMat);
        leftTemple.position.set(-0.95, 0.12, -0.6);
        leftTemple.rotation.y = -0.08;
        group.add(leftTemple);

        const rightTemple = new THREE.Mesh(templeGeo, frameMat);
        rightTemple.position.set(0.95, 0.12, -0.6);
        rightTemple.rotation.y = 0.08;
        group.add(rightTemple);

        group.scale.set(1.2, 1.2, 1.2);
        state.itemGroup.add(group);
        break;
      }

      case 'earrings': {
        // Luna Mini Hoops / Pearl Drop Earrings
        function createEarring(isPearl = false) {
          const g = new THREE.Group();
          // Huggie loop
          const hoopGeo = new THREE.TorusGeometry(0.12, 0.025, 16, 32, Math.PI * 1.7);
          const hoop = new THREE.Mesh(hoopGeo, goldMat);
          g.add(hoop);

          // Baroque pearl drop
          const pearlGeo = new THREE.SphereGeometry(0.09, 24, 24);
          pearlGeo.scale(0.85, 1.3, 0.9);
          const pearl = new THREE.Mesh(pearlGeo, pearlMat);
          pearl.position.set(0, -0.22, 0);
          g.add(pearl);

          return g;
        }

        const leftEarring = createEarring();
        const rightEarring = createEarring();
        rightEarring.scale.x *= -1;

        state.itemLeftGroup.add(leftEarring);
        state.itemRightGroup.add(rightEarring);
        break;
      }

      case 'necklace': {
        const group = new THREE.Group();
        // Golden chain curve
        const curve = new THREE.CatmullRomCurve3([
          new THREE.Vector3(-0.65, 0.45, -0.3),
          new THREE.Vector3(-0.45, 0.05, 0.05),
          new THREE.Vector3(0, -0.25, 0.18),
          new THREE.Vector3(0.45, 0.05, 0.05),
          new THREE.Vector3(0.65, 0.45, -0.3)
        ]);
        const chainGeo = new THREE.TubeGeometry(curve, 48, 0.016, 12, false);
        const chain = new THREE.Mesh(chainGeo, goldMat);
        group.add(chain);

        // Medallion / Sol Disc
        const discGeo = new THREE.CylinderGeometry(0.15, 0.15, 0.02, 32);
        discGeo.rotateX(Math.PI / 2);
        const disc = new THREE.Mesh(discGeo, goldMat);
        disc.position.set(0, -0.38, 0.2);
        group.add(disc);

        // Small jewel in center of disc
        const stoneGeo = new THREE.SphereGeometry(0.035, 16, 16);
        const stone = new THREE.Mesh(stoneGeo, pearlMat);
        stone.position.set(0, -0.38, 0.22);
        group.add(stone);

        state.itemGroup.add(group);
        break;
      }

      case 'watch': {
        const group = new THREE.Group();
        // Watch Case
        const caseGeo = new THREE.CylinderGeometry(0.42, 0.42, 0.12, 36);
        caseGeo.rotateX(Math.PI / 2);
        const watchCase = new THREE.Mesh(caseGeo, brushedSteelMat);
        group.add(watchCase);

        // Fluted Golden Bezel
        const bezelGeo = new THREE.TorusGeometry(0.4, 0.04, 16, 36);
        const bezel = new THREE.Mesh(bezelGeo, goldMat);
        bezel.position.z = 0.06;
        group.add(bezel);

        // Watch Dial
        const dialGeo = new THREE.CircleGeometry(0.36, 36);
        const dialMat = new THREE.MeshStandardMaterial({ color: 0x18241c, roughness: 0.3 });
        const dial = new THREE.Mesh(dialGeo, dialMat);
        dial.position.z = 0.07;
        group.add(dial);

        // Hour / Minute Hands
        const handGeo = new THREE.BoxGeometry(0.02, 0.22, 0.01);
        const hand = new THREE.Mesh(handGeo, goldMat);
        hand.position.set(0, 0.08, 0.08);
        hand.rotation.z = 0.65;
        group.add(hand);

        // Winding Crown
        const crownGeo = new THREE.CylinderGeometry(0.04, 0.04, 0.08, 16);
        crownGeo.rotateZ(Math.PI / 2);
        const crown = new THREE.Mesh(crownGeo, goldMat);
        crown.position.set(0.46, 0, 0);
        group.add(crown);

        // Watch Strap Ring / Bracelet
        const strapGeo = new THREE.TorusGeometry(0.5, 0.08, 16, 40, Math.PI);
        strapGeo.rotateX(Math.PI / 2);
        const strap = new THREE.Mesh(strapGeo, brushedSteelMat);
        strap.scale.set(0.8, 1.05, 1);
        group.add(strap);

        state.itemGroup.add(group);
        break;
      }

      case 'bracelet': {
        // Forma Brushed Steel Cuff / Mira Bracelet
        const group = new THREE.Group();
        const cuffGeo = new THREE.TorusGeometry(0.46, 0.075, 20, 48, Math.PI * 1.68);
        cuffGeo.rotateX(Math.PI / 2);
        const cuff = new THREE.Mesh(cuffGeo, brushedSteelMat);
        group.add(cuff);

        // Golden Accent End Balls
        const ballGeo = new THREE.SphereGeometry(0.09, 16, 16);
        const ball1 = new THREE.Mesh(ballGeo, goldMat);
        ball1.position.set(-0.25, -0.42, 0);
        group.add(ball1);

        const ball2 = new THREE.Mesh(ballGeo, goldMat);
        ball2.position.set(0.25, -0.42, 0);
        group.add(ball2);

        state.itemGroup.add(group);
        break;
      }

      case 'ring': {
        // Everyday Signet Ring
        const group = new THREE.Group();
        // Ring Band
        const bandGeo = new THREE.TorusGeometry(0.18, 0.035, 16, 32);
        const band = new THREE.Mesh(bandGeo, silverMat);
        group.add(band);

        // Signet Top Crest
        const signetGeo = new THREE.BoxGeometry(0.14, 0.06, 0.16);
        const signet = new THREE.Mesh(signetGeo, silverMat);
        signet.position.set(0, 0.18, 0);
        group.add(signet);

        // Golden Emblem Inlay
        const inlayGeo = new THREE.CircleGeometry(0.045, 16);
        inlayGeo.rotateX(-Math.PI / 2);
        const inlay = new THREE.Mesh(inlayGeo, goldMat);
        inlay.position.set(0, 0.215, 0);
        group.add(inlay);

        state.itemGroup.add(group);
        break;
      }

      default:
        break;
    }
  }

  // --- Computer Vision Tracking Pipelines ---
  function initTracking() {
    if (state.tracker) {
      state.tracker.close();
      state.tracker = null;
    }

    if (state.trackerType === 'face') {
      state.tracker = new window.FaceMesh({
        locateFile: (file) => `https://cdn.jsdelivr.net/npm/@mediapipe/face_mesh/${file}`
      });
      state.tracker.setOptions({
        maxNumFaces: 1,
        refineLandmarks: true,
        minDetectionConfidence: 0.5,
        minTrackingConfidence: 0.5
      });
      state.tracker.onResults(onFaceResults);
    } else {
      state.tracker = new window.Hands({
        locateFile: (file) => `https://cdn.jsdelivr.net/npm/@mediapipe/hands/${file}`
      });
      state.tracker.setOptions({
        maxNumHands: 1,
        modelComplexity: 1,
        minDetectionConfidence: 0.5,
        minTrackingConfidence: 0.5
      });
      state.tracker.onResults(onHandResults);
    }

    state.isTracking = true;
    startRenderLoop();
  }

  // Tracking Loop: sends video frame to MediaPipe
  let isProcessingFrame = false;
  async function processVideoFrame() {
    if (!state.isTracking || !dom.video || dom.video.readyState < 2 || isProcessingFrame) return;
    isProcessingFrame = true;
    try {
      if (state.tracker) {
        await state.tracker.send({ image: dom.video });
      }
    } catch (e) {
      // Ignore dropped frame
    } finally {
      isProcessingFrame = false;
    }
  }

  // --- Face Results Handler (Sunglasses, Earrings, Necklace) ---
  function onFaceResults(results) {
    if (!state.isOpen || state.mode !== 'ar') return;

    if (!results.multiFaceLandmarks || results.multiFaceLandmarks.length === 0) {
      updateStatus('Searching for face…', true);
      // Softly hide models if no face
      if (state.itemGroup) state.itemGroup.visible = false;
      if (state.itemLeftGroup) state.itemLeftGroup.visible = false;
      if (state.itemRightGroup) state.itemRightGroup.visible = false;
      if (state.occluderGroup) state.occluderGroup.visible = false;
      return;
    }

    hideStatus();
    if (state.itemGroup) state.itemGroup.visible = true;
    if (state.itemLeftGroup) state.itemLeftGroup.visible = true;
    if (state.itemRightGroup) state.itemRightGroup.visible = true;
    if (state.occluderGroup) state.occluderGroup.visible = true;

    const lm = results.multiFaceLandmarks[0];
    const width = dom.canvas.width;
    const height = dom.canvas.height;
    const aspect = width / height;

    // Helper: Screen Normalized (0..1) -> 3D Camera Coordinate
    function toWorld(index, depthScale = 1.0) {
      const p = lm[index];
      // Map to 3D world space at z = -4.5
      const z = -4.5 + (p.z || 0) * depthScale * 2.5;
      const fovRad = (state.camera.fov * Math.PI) / 180;
      const vHeight = 2 * Math.tan(fovRad / 2) * Math.abs(z);
      const vWidth = vHeight * aspect;

      // Note: Video is mirrored for front-facing camera
      const xNorm = state.cameraFacing === 'user' ? (1.0 - p.x) : p.x;
      const x = (xNorm - 0.5) * vWidth;
      const y = -(p.y - 0.5) * vHeight;
      return new THREE.Vector3(x, y, z);
    }

    // Key Landmarks:
    // Nose bridge: 168 (between eyes), 6 (bridge), 1 (nose tip)
    // Left eye corner: 33, Right eye corner: 263
    // Temples / Ears: 234 (left), 454 (right)
    // Earlobes: 177 (left lobe), 401 (right lobe)
    // Chin: 152
    const noseBridge = toWorld(168);
    const templeL = toWorld(234);
    const templeR = toWorld(454);
    const chin = toWorld(152);
    const earLobeL = toWorld(177);
    const earLobeR = toWorld(401);

    // Compute Face Pose Vectors
    const eyeVec = new THREE.Vector3().subVectors(templeR, templeL);
    const faceWidth = eyeVec.length();
    const faceUp = new THREE.Vector3().subVectors(noseBridge, chin).normalize();
    const faceRight = eyeVec.clone().normalize();
    const faceNormal = new THREE.Vector3().crossVectors(faceRight, faceUp).normalize();

    // Yaw, Pitch, Roll calculation
    const rotEuler = new THREE.Euler(
      Math.asin(Math.max(-1, Math.min(1, -faceUp.z))),
      Math.atan2(faceNormal.x, faceNormal.z),
      Math.atan2(faceRight.y, faceRight.x),
      'YXZ'
    );

    // Base calibration scale
    const baseScale = (faceWidth * 0.72) * state.scale * state.userScale;

    // Smooth position & rotation interpolation
    lerpTransform(noseBridge, rotEuler, baseScale);

    if (state.tryOnType === 'sunglasses') {
      state.itemGroup.position.copy(state.smoothedPos);
      state.itemGroup.position.x += state.offsetX * 0.1;
      state.itemGroup.position.y += (state.offsetY * 0.1) - 0.04;
      state.itemGroup.position.z += (state.offsetZ * 0.1) + 0.08;

      state.itemGroup.rotation.set(
        state.smoothedRot.x + (state.rotX * Math.PI) / 180,
        state.smoothedRot.y + (state.rotY * Math.PI) / 180,
        state.smoothedRot.z + (state.rotZ * Math.PI) / 180
      );
      state.itemGroup.scale.setScalar(state.smoothedScale);

      // Occluder tracks head center
      state.occluderGroup.position.copy(noseBridge);
      state.occluderGroup.rotation.copy(state.itemGroup.rotation);
      state.occluderGroup.scale.setScalar(baseScale * 1.15);
    } else if (state.tryOnType === 'earrings') {
      // Left Earring
      state.itemLeftGroup.position.copy(templeL);
      state.itemLeftGroup.position.y -= 0.15 * baseScale;
      state.itemLeftGroup.rotation.set(
        state.smoothedRot.x * 0.4,
        state.smoothedRot.y,
        state.smoothedRot.z * 0.4
      );
      state.itemLeftGroup.scale.setScalar(baseScale * 0.65);

      // Right Earring
      state.itemRightGroup.position.copy(templeR);
      state.itemRightGroup.position.y -= 0.15 * baseScale;
      state.itemRightGroup.rotation.set(
        state.smoothedRot.x * 0.4,
        state.smoothedRot.y,
        state.smoothedRot.z * 0.4
      );
      state.itemRightGroup.scale.setScalar(baseScale * 0.65);

      state.occluderGroup.position.copy(noseBridge);
      state.occluderGroup.rotation.set(state.smoothedRot.x, state.smoothedRot.y, state.smoothedRot.z);
      state.occluderGroup.scale.setScalar(baseScale * 1.15);
    } else if (state.tryOnType === 'necklace') {
      // Necklace placed below chin at neck base
      const neckBase = chin.clone().addScaledVector(faceUp, -0.65 * baseScale);
      neckBase.z -= 0.05;

      state.itemGroup.position.copy(neckBase);
      state.itemGroup.position.x += state.offsetX * 0.1;
      state.itemGroup.position.y += state.offsetY * 0.1;
      state.itemGroup.position.z += state.offsetZ * 0.1;

      // Necklace rotates gently with head turn but maintains gravity pull
      state.itemGroup.rotation.set(
        state.smoothedRot.x * 0.35,
        state.smoothedRot.y * 0.65,
        state.smoothedRot.z * 0.3
      );
      state.itemGroup.scale.setScalar(baseScale * 1.35);

      state.occluderGroup.position.copy(neckBase);
      state.occluderGroup.rotation.set(state.smoothedRot.x * 0.35, state.smoothedRot.y * 0.65, 0);
      state.occluderGroup.scale.setScalar(baseScale * 1.25);
    }
  }

  // --- Hand Results Handler (Ring, Watch, Bracelet) ---
  function onHandResults(results) {
    if (!state.isOpen || state.mode !== 'ar') return;

    if (!results.multiHandLandmarks || results.multiHandLandmarks.length === 0) {
      updateStatus('Hold hand up to camera…', true);
      if (state.itemGroup) state.itemGroup.visible = false;
      if (state.occluderGroup) state.occluderGroup.visible = false;
      return;
    }

    hideStatus();
    if (state.itemGroup) state.itemGroup.visible = true;
    if (state.occluderGroup) state.occluderGroup.visible = true;

    const lm = results.multiHandLandmarks[0];
    const width = dom.canvas.width;
    const height = dom.canvas.height;
    const aspect = width / height;

    function toWorld(index) {
      const p = lm[index];
      const z = -4.0 + (p.z || 0) * 2.2;
      const fovRad = (state.camera.fov * Math.PI) / 180;
      const vHeight = 2 * Math.tan(fovRad / 2) * Math.abs(z);
      const vWidth = vHeight * aspect;

      const xNorm = state.cameraFacing === 'user' ? (1.0 - p.x) : p.x;
      const x = (xNorm - 0.5) * vWidth;
      const y = -(p.y - 0.5) * vHeight;
      return new THREE.Vector3(x, y, z);
    }

    // Hand Landmarks:
    // 0: Wrist
    // 5: Index MCP, 17: Pinky MCP
    // 13: Ring MCP, 14: Ring PIP, 15: Ring DIP
    const wrist = toWorld(0);
    const indexMCP = toWorld(5);
    const pinkyMCP = toWorld(17);
    const ringMCP = toWorld(13);
    const ringPIP = toWorld(14);

    if (state.tryOnType === 'ring') {
      // Ring placed on ring finger phalanx between MCP and PIP
      const ringPos = new THREE.Vector3().lerpVectors(ringMCP, ringPIP, 0.45);
      const fingerDir = new THREE.Vector3().subVectors(ringPIP, ringMCP).normalize();
      const fingerWidth = ringMCP.distanceTo(pinkyMCP) * 0.35;

      const rotMatrix = new THREE.Matrix4().lookAt(
        new THREE.Vector3(0, 0, 0),
        fingerDir,
        new THREE.Vector3(0, 1, 0)
      );
      const rotEuler = new THREE.Euler().setFromRotationMatrix(rotMatrix);

      const baseScale = fingerWidth * 3.2 * state.scale * state.userScale;
      lerpTransform(ringPos, rotEuler, baseScale);

      state.itemGroup.position.copy(state.smoothedPos);
      state.itemGroup.position.x += state.offsetX * 0.05;
      state.itemGroup.position.y += state.offsetY * 0.05;
      state.itemGroup.position.z += state.offsetZ * 0.05;

      state.itemGroup.rotation.set(
        state.smoothedRot.x + (state.rotX * Math.PI) / 180,
        state.smoothedRot.y + (state.rotY * Math.PI) / 180,
        state.smoothedRot.z + (state.rotZ * Math.PI) / 180
      );
      state.itemGroup.scale.setScalar(state.smoothedScale);

      state.occluderGroup.position.copy(state.itemGroup.position);
      state.occluderGroup.rotation.copy(state.itemGroup.rotation);
      state.occluderGroup.scale.setScalar(state.smoothedScale);
    } else {
      // Watch or Bracelet placed at wrist
      const palmCenter = new THREE.Vector3().lerpVectors(indexMCP, pinkyMCP, 0.5);
      const handDir = new THREE.Vector3().subVectors(palmCenter, wrist).normalize();
      const palmWidth = indexMCP.distanceTo(pinkyMCP);
      const palmNormal = new THREE.Vector3().crossVectors(
        new THREE.Vector3().subVectors(indexMCP, wrist),
        new THREE.Vector3().subVectors(pinkyMCP, wrist)
      ).normalize();

      // Wrist position slightly behind hand base
      const wristPos = wrist.clone().addScaledVector(handDir, -0.05);

      const rotMatrix = new THREE.Matrix4().lookAt(
        new THREE.Vector3(0, 0, 0),
        palmNormal,
        handDir
      );
      const rotEuler = new THREE.Euler().setFromRotationMatrix(rotMatrix);

      const baseScale = palmWidth * 2.2 * state.scale * state.userScale;
      lerpTransform(wristPos, rotEuler, baseScale);

      state.itemGroup.position.copy(state.smoothedPos);
      state.itemGroup.position.x += state.offsetX * 0.1;
      state.itemGroup.position.y += state.offsetY * 0.1;
      state.itemGroup.position.z += state.offsetZ * 0.1;

      state.itemGroup.rotation.set(
        state.smoothedRot.x + (state.rotX * Math.PI) / 180,
        state.smoothedRot.y + (state.rotY * Math.PI) / 180,
        state.smoothedRot.z + (state.rotZ * Math.PI) / 180
      );
      state.itemGroup.scale.setScalar(state.smoothedScale);

      state.occluderGroup.position.copy(state.itemGroup.position);
      state.occluderGroup.rotation.copy(state.itemGroup.rotation);
      state.occluderGroup.scale.setScalar(state.smoothedScale * 0.95);
    }
  }

  // Linear Interpolation for Jitter Reduction
  function lerpTransform(targetPos, targetEuler, targetScale) {
    const alpha = 0.35; // Smoothing factor
    state.smoothedPos.x += (targetPos.x - state.smoothedPos.x) * alpha;
    state.smoothedPos.y += (targetPos.y - state.smoothedPos.y) * alpha;
    state.smoothedPos.z += (targetPos.z - state.smoothedPos.z) * alpha;

    state.smoothedRot.x += (targetEuler.x - state.smoothedRot.x) * alpha;
    state.smoothedRot.y += (targetEuler.y - state.smoothedRot.y) * alpha;
    state.smoothedRot.z += (targetEuler.z - state.smoothedRot.z) * alpha;

    state.smoothedScale += (targetScale - state.smoothedScale) * alpha;
  }

  // --- Render Loop ---
  function startRenderLoop() {
    if (state.rafId) cancelAnimationFrame(state.rafId);

    const tick = () => {
      if (!state.isOpen) return;

      if (state.mode === 'ar') {
        processVideoFrame();
      } else if (state.mode === 'studio' && state.orbitControls) {
        state.orbitControls.update();
      }

      if (state.renderer && state.scene && state.camera) {
        state.renderer.render(state.scene, state.camera);
      }

      state.rafId = requestAnimationFrame(tick);
    };

    state.rafId = requestAnimationFrame(tick);
  }

  // --- Studio 3D Mode vs Live AR Camera Mode ---
  function setStudioMode(isStudio) {
    state.mode = isStudio ? 'studio' : 'ar';
    if (isStudio) {
      dom.toggle3D.classList.add('active');
      dom.toggle3D.title = 'Switch to Live Camera';
      if (state.orbitControls) {
        state.orbitControls.enabled = true;
        state.camera.position.set(0, 0, 3.2);
        state.orbitControls.target.set(0, 0, 0);
        state.orbitControls.update();
      }
      if (state.itemGroup) {
        state.itemGroup.position.set(0, 0, 0);
        state.itemGroup.rotation.set(0, 0, 0);
        state.itemGroup.scale.setScalar(1.5);
        state.itemGroup.visible = true;
      }
      if (state.occluderGroup) state.occluderGroup.visible = false;
      dom.video.style.opacity = '0';
    } else {
      dom.toggle3D.classList.remove('active');
      dom.toggle3D.title = 'Toggle 3D Studio Inspection';
      if (state.orbitControls) state.orbitControls.enabled = false;
      dom.fallbackNotice.hidden = true;
      dom.video.style.opacity = '1';
      setupOccluders();
      startCamera();
    }
  }

  // --- Snapshot / Photo Capture with Canvas Compositing ---
  function captureSnapshot() {
    const w = dom.canvas.width;
    const h = dom.canvas.height;
    const offscreen = document.createElement('canvas');
    offscreen.width = w;
    offscreen.height = h;
    const ctx = offscreen.getContext('2d');

    // 1. Draw video feed (mirrored if user-facing)
    if (dom.video && dom.video.readyState >= 2 && state.mode === 'ar') {
      ctx.save();
      if (state.cameraFacing === 'user') {
        ctx.translate(w, 0);
        ctx.scale(-1, 1);
      }
      ctx.drawImage(dom.video, 0, 0, w, h);
      ctx.restore();
    } else {
      // Studio background gradient
      const grad = ctx.createRadialGradient(w / 2, h / 2, 40, w / 2, h / 2, w / 1.4);
      grad.addColorStop(0, '#fbf8f2');
      grad.addColorStop(1, '#dfd8cb');
      ctx.fillStyle = grad;
      ctx.fillRect(0, 0, w, h);
    }

    // 2. Draw WebGL 3D overlay
    ctx.drawImage(dom.canvas, 0, 0, w, h);

    // 3. Draw Watermark & Branding Badge
    ctx.fillStyle = 'rgba(33, 30, 25, 0.75)';
    ctx.font = '600 24px "DM Sans", sans-serif';
    ctx.fillText('KENZ', 36, h - 50);
    ctx.font = '400 15px "DM Sans", sans-serif';
    ctx.fillStyle = 'rgba(33, 30, 25, 0.55)';
    ctx.fillText(`${state.productName} · ${state.productPrice}`, 36, h - 26);

    // 4. Output Photo
    const dataUrl = offscreen.toDataURL('image/png');
    dom.snapshotImg.src = dataUrl;
    dom.downloadPhoto.href = dataUrl;
    dom.downloadPhoto.download = `KENZ-${state.productName.replace(/\s+/g, '-')}-TryOn.png`;
    dom.snapshotOverlay.hidden = false;
  }

  // --- Window Resize & Orientation ---
  function onResize() {
    if (!state.renderer || !dom.viewport) return;
    const w = dom.viewport.clientWidth;
    const h = dom.viewport.clientHeight;
    state.camera.aspect = w / h;
    state.camera.updateProjectionMatrix();
    state.renderer.setSize(w, h);
  }

  // --- Touch & Gesture Handlers (Pinch to scale, drag position) ---
  function initGestures() {
    dom.viewport.addEventListener('touchstart', (e) => {
      if (e.touches.length === 2) {
        const dx = e.touches[0].clientX - e.touches[1].clientX;
        const dy = e.touches[0].clientY - e.touches[1].clientY;
        state.touchStartDist = Math.hypot(dx, dy);
        state.touchStartScale = state.userScale;
      }
    }, { passive: true });

    dom.viewport.addEventListener('touchmove', (e) => {
      if (e.touches.length === 2 && state.touchStartDist > 0) {
        const dx = e.touches[0].clientX - e.touches[1].clientX;
        const dy = e.touches[0].clientY - e.touches[1].clientY;
        const dist = Math.hypot(dx, dy);
        const factor = dist / state.touchStartDist;
        state.userScale = Math.max(0.5, Math.min(2.0, state.touchStartScale * factor));
        dom.scaleSlider.value = state.userScale.toFixed(2);
      }
    }, { passive: true });

    dom.viewport.addEventListener('touchend', () => {
      state.touchStartDist = 0;
    }, { passive: true });
  }

  // --- Public Interface: Open and Close VTO ---
  async function open(productData) {
    initDom();
    state.isOpen = true;
    state.tryOnType = (productData.tryOnType || 'sunglasses').toLowerCase();
    state.modelUrl = productData.modelUrl || '';
    state.productName = productData.productName || 'KENZ Accessory';
    state.productPrice = productData.productPrice || '';
    state.productImage = productData.productImage || '';
    state.scale = parseFloat(productData.scale) || 1.0;
    state.offsetX = parseFloat(productData.offsetX) || 0.0;
    state.offsetY = parseFloat(productData.offsetY) || 0.0;
    state.offsetZ = parseFloat(productData.offsetZ) || 0.0;
    state.rotX = parseFloat(productData.rotX) || 0.0;
    state.rotY = parseFloat(productData.rotY) || 0.0;
    state.rotZ = parseFloat(productData.rotZ) || 0.0;
    state.userScale = 1.0;

    dom.title.textContent = state.productName;
    dom.price.textContent = state.productPrice;
    dom.scaleSlider.value = '1.0';
    dom.modal.hidden = false;
    dom.modal.classList.add('active');
    dom.modal.setAttribute('aria-hidden', 'false');
    document.body.style.overflow = 'hidden';

    updateStatus('Initializing camera & 3D pipeline…');

    try {
      await ensureDependencies();
      if (!state.scene) initThree();
      setupOccluders();
      await loadProductModel();
      await startCamera();
      initGestures();
    } catch (err) {
      console.error('VTO initialization error:', err);
      showFallbackStudio(err.message);
    }
  }

  function close() {
    state.isOpen = false;
    stopCamera();
    if (state.rafId) cancelAnimationFrame(state.rafId);
    if (dom.modal) {
      dom.modal.hidden = true;
      dom.modal.classList.remove('active');
      dom.modal.setAttribute('aria-hidden', 'true');
    }
    if (dom.snapshotOverlay) dom.snapshotOverlay.hidden = true;
    document.body.style.overflow = '';
  }

  // --- Event Binding ---
  function bindEvents() {
    initDom();

    // Trigger buttons on product pages
    document.addEventListener('click', (e) => {
      const btn = e.target.closest('#start-vto, .start-vto-btn');
      if (btn) {
        e.preventDefault();
        open({
          tryOnType: btn.dataset.tryonType,
          modelUrl: btn.dataset.modelUrl,
          scale: btn.dataset.scale,
          offsetX: btn.dataset.offsetX,
          offsetY: btn.dataset.offsetY,
          offsetZ: btn.dataset.offsetZ,
          rotX: btn.dataset.rotX,
          rotY: btn.dataset.rotY,
          rotZ: btn.dataset.rotZ,
          productName: btn.dataset.productName,
          productPrice: btn.dataset.productPrice,
          productImage: btn.dataset.productImage
        });
      }
    });

    if (dom.closeBtn) dom.closeBtn.addEventListener('click', close);

    // Escape key
    window.addEventListener('keydown', (e) => {
      if (e.key === 'Escape' && state.isOpen) close();
    });

    // Flip Camera
    if (dom.switchCam) {
      dom.switchCam.addEventListener('click', () => {
        state.cameraFacing = state.cameraFacing === 'user' ? 'environment' : 'user';
        startCamera();
      });
    }

    // Toggle 3D Studio Inspection
    if (dom.toggle3D) {
      dom.toggle3D.addEventListener('click', () => {
        setStudioMode(state.mode !== 'studio');
      });
    }

    // Scale Slider
    if (dom.scaleSlider) {
      dom.scaleSlider.addEventListener('input', (e) => {
        state.userScale = parseFloat(e.target.value) || 1.0;
      });
    }

    // Reset Calibration
    if (dom.resetCal) {
      dom.resetCal.addEventListener('click', () => {
        state.userScale = 1.0;
        dom.scaleSlider.value = '1.0';
      });
    }

    // Snapshot button
    if (dom.snapshotBtn) dom.snapshotBtn.addEventListener('click', captureSnapshot);
    if (dom.dismissPhoto) dom.dismissPhoto.addEventListener('click', () => { dom.snapshotOverlay.hidden = true; });
    if (dom.retryCamBtn) dom.retryCamBtn.addEventListener('click', () => setStudioMode(false));

    // Add to bag from VTO view
    if (dom.addBagBtn) {
      dom.addBagBtn.addEventListener('click', () => {
        const detailAdd = document.getElementById('detail-add');
        if (detailAdd) detailAdd.click();
        close();
      });
    }

    window.addEventListener('resize', onResize);
    window.addEventListener('orientationchange', () => setTimeout(onResize, 200));
  }

  // Self-init on DOMContentLoaded
  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bindEvents);
  } else {
    bindEvents();
  }

  // Expose to window for manual invoking or admin test preview
  window.KenzVTO = {
    open,
    close,
    captureSnapshot,
    setStudioMode,
    getState: () => ({ ...state })
  };
})();
