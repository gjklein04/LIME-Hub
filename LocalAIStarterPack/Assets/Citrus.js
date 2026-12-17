  // One small, non-interactive scene above the editor. Keep it outside the
  // editable tree so it cannot become part of a draft or swallow a click.
  const citrus=document.createElement('span');
  citrus.id='limeCitrus';
  citrus.setAttribute('aria-hidden','true');
  citrus.style.cssText='position:absolute;z-index:1;bottom:100%;right:14px;width:100px;height:50px;pointer-events:none;user-select:none';
  const citrusRoot=citrus.attachShadow({mode:'open'});
  function fruit(lemon){
    const shape=lemon?'M-13 1Q-17-3-12-5C-9-15 7-16 11-7Q18-5 14 0C13 11-5 14-11 6Z':
      'M-13 0C-13-16 11-18 13-3S-11 16-13 0Z';
    return `<g transform="translate(${lemon?74:26} 36)"><g class="${lemon?'lemon':'lime'}">
      <path d="M-5 7l-1 5h-3M5 7l1 5h3" stroke-width="2.6"/>
      <path d="M-11 2q-4 1-5-4M11 2q5 2 6-4" stroke-width="2.3"/>
      <path d="M-1-11Q-2-21 ${lemon?-11:10}-18Q${lemon?-9:10}-12-1-11Z" fill="#58da79"/>
      <path d="${shape}" fill="url(#${lemon?'gold':'green'})"/>
      <path d="M-8-6q2-3 5-3" stroke="white" opacity=".76" stroke-width="2"/>
      <g transform="translate(${lemon?-1.8:1.8} 0)">
        <path d="M-8 3h2M6 3h2" stroke="#f38060" stroke-width="2.6"/>
        <g class="blink" fill="#15372a" stroke="none"><ellipse cx="-4" rx="1.55" ry="2.3"/><ellipse cx="4" rx="1.55" ry="2.3"/></g>
        <path d="M-2 3q2 3 4 0"/>
      </g>
    </g></g>`;
  }
  citrusRoot.innerHTML=`<style>
    svg{display:block;overflow:visible;filter:drop-shadow(0 1px 1px #05130f55)}
    .lime,.lemon{transform-origin:0 10px;animation:lime 12s ease-in-out infinite}
    .lemon{animation-name:lemon}
    .blink{animation:blink 3.8s linear infinite}
    .lemon .blink{animation-delay:-1.2s}
    .star{animation:toss 12s ease-in-out infinite}
    @keyframes blink{0%,46%,50%,100%{transform:scaleY(1)}48%{transform:scaleY(.08)}}
    @keyframes lime{
      0%,20%,43%,72%,100%{transform:none}
      6%,27%,83%{transform:rotate(9deg)}
      9%,30%,53%{transform:scale(1.1,.85)}
      13%,34%{transform:translateY(-8px) rotate(-13deg)}
      58%,62%{transform:translateX(9px) rotate(8deg)}
      67%{transform:translate(-4px,-7px) rotate(-24deg)}
      89%,95%{transform:rotate(-8deg)}
    }
    @keyframes lemon{
      0%,15%,41%,77%,100%{transform:none}
      10%,36%,85%{transform:rotate(-10deg)}
      19%,52%,65%{transform:scale(1.1,.85)}
      23%{transform:translateY(-9px) rotate(14deg)}
      58%,62%{transform:translateX(-9px) rotate(-8deg)}
      69%{transform:translate(5px,-14px) rotate(180deg)}
      74%{transform:translateX(4px) rotate(360deg)}
      75%{transform:rotate(360deg);animation-timing-function:step-end}
      91%,96%{transform:rotate(8deg)}
    }
    @keyframes toss{
      0%,7%,40%,100%{opacity:0;transform:translate(41px,33px) scale(.1)}
      10%{opacity:1;transform:translate(41px,30px)}
      15%{transform:translate(50px,8px) rotate(160deg)}
      20%,22%{transform:translate(59px,31px) rotate(250deg)}
      26%{transform:translate(50px,7px) rotate(380deg)}
      31%{opacity:1;transform:translate(41px,29px) rotate(480deg)}
      37%{opacity:0;transform:translate(49px,6px) rotate(620deg)}
    }
    @media(prefers-reduced-motion:reduce){*{animation:none!important}.star{display:none}}
  </style><svg viewBox="0 0 100 50" fill="none" stroke="#183728" stroke-linejoin="round" stroke-linecap="round" stroke-width="1.55">
    <defs><linearGradient id="green" x2=".4" y2="1"><stop stop-color="#dbff77"/><stop offset="1" stop-color="#36d75b"/></linearGradient>
    <linearGradient id="gold" x2=".4" y2="1"><stop stop-color="#fff796"/><stop offset="1" stop-color="#ffb721"/></linearGradient></defs>
    ${fruit(false)}${fruit(true)}
    <path class="star" fill="#ffed7c" stroke="#ffb830" d="M0-5L1.5-1.6 5 0 1.5 1.5 0 5-1.5 1.5-5 0-1.5-1.6Z"/>
  </svg>`;
  function mountCitrus(){
    const target=card();
    if(!target || target===citrus.parentElement) return;
    if(getComputedStyle(target).position==='static') target.style.position='relative';
    target.append(citrus);
  }
