// Browser-only boundary: Firebase SDK calls and localStorage access.
// Rendering, filtering, validation, migration policy and state live in C#.
let auth, authSdk, cloudSdk, db, sink, stopAuth, stopTasks, verifier, confirmation, transport;
const notify = (method, ...args) => sink?.invokeMethodAsync(method, ...args).catch(() => {});
export function createTaskTransport(db, sdk) {
  const collection = uid => sdk.collection(db, 'users', uid, 'tasks');
  const ref = (uid, id) => sdk.doc(collection(uid), id);
  const stamp = () => sdk.serverTimestamp();
  const data = item => ({text:item.text, category:item.category, done:item.done, daily:item.daily??false, completedDay:item.completedDay??null, dueDay:item.dueDay??null, priority:item.priority??4, createdAt:stamp(), updatedAt:stamp()});
  return {
    listen(uid, next, error) {
      return sdk.onSnapshot(collection(uid), {includeMetadataChanges:true}, snapshot => next(
        snapshot.docs.map(doc => ({id:doc.id, text:doc.data().text, category:doc.data().category, done:doc.data().done, daily:doc.data().daily??false, completedDay:doc.data().completedDay??null, dueDay:doc.data().dueDay??null, priority:doc.data().priority??4, createdAt:doc.data().createdAt ? Math.floor(doc.data().createdAt.toMillis()) : null})),
        snapshot.metadata), error);
    },
    add: (uid,item) => sdk.setDoc(ref(uid,item.id),data(item)),
    toggle: (uid,id,done,completedDay) => sdk.updateDoc(ref(uid,id),{done,completedDay:done?(completedDay??null):null,updatedAt:stamp()}),
    edit(uid,id,text,category,daily=false,dueDay,priority) {
      // Read recurrence in a transaction so a text edit cannot undo a concurrent completion.
      return sdk.runTransaction(db,async transaction=>{
        const task=ref(uid,id), snapshot=await transaction.get(task);
        if(!snapshot.exists())throw new Error('Task no longer exists');
        const changed=(snapshot.data().daily??false)!==daily;
        transaction.update(task,{text,category,daily,...(dueDay!==undefined?{dueDay}:{}),...(priority!==undefined?{priority}:{}),...(changed?{done:false,completedDay:null}:{}),updatedAt:stamp()});
      });
    },
    remove: (uid,id) => sdk.deleteDoc(ref(uid,id)),
    deleteBatch(uid,ids) {
      return sdk.runTransaction(db,async transaction=>{
        const tasks=ids.map(id=>ref(uid,id));
        const snapshots=await Promise.all(tasks.map(task=>transaction.get(task)));
        snapshots.forEach((snapshot,index)=>{if(snapshot.exists()&&snapshot.data().done&&!snapshot.data().daily)transaction.delete(tasks[index]);});
      });
    },
    restore(uid,before,expected) {
      const ids=[...new Set([...before,...expected].map(item=>item.id))];
      if(ids.length>200)throw new Error('Undo batch is too large');
      const originals=new Map(before.map(item=>[item.id,item]));
      const expectedById=new Map(expected.map(item=>[item.id,item]));
      const matches=(snapshot,item)=>{
        if(!snapshot.exists())return !item;
        if(!item)return false;
        const current=snapshot.data();
        return current.text===item.text&&current.category===item.category&&current.done===item.done
          &&(current.daily??false)===(item.daily??false)&&(current.completedDay??null)===(item.completedDay??null)
          &&(current.dueDay??null)===(item.dueDay??null)&&(current.priority??4)===(item.priority??4)
          &&(item.createdAt==null||Math.floor(current.createdAt.toMillis())===item.createdAt);
      };
      return sdk.runTransaction(db,async transaction=>{
        // Validate every task before writing any: a newer device edit cancels the whole undo.
        const tasks=ids.map(id=>ref(uid,id));
        const snapshots=await Promise.all(tasks.map(task=>transaction.get(task)));
        if(snapshots.some((snapshot,index)=>!matches(snapshot,expectedById.get(ids[index]))))return false;
        ids.forEach((id,index)=>{
          const original=originals.get(id);
          if(!original){transaction.delete(tasks[index]);return;}
          const restored=data(original);
          // Existing task creation times are immutable. Deleted tasks must be recreated
          // with a server creation time under the existing, unchanged security rules.
          if(snapshots[index].exists())restored.createdAt=snapshots[index].data().createdAt;
          transaction.set(tasks[index],restored);
        });
        return true;
      });
    },
    importBatch(uid,items) {
      return sdk.runTransaction(db,async transaction=>{
        const existing=await Promise.all(items.map(item=>transaction.get(ref(uid,item.id))));
        items.forEach((item,index)=>{if(!existing[index].exists())transaction.set(ref(uid,item.id),data(item));});
      });
    }
  };
}
export async function initialize(config, receiver) {
  const [app,identity,cloud]=await Promise.all([
    import('https://www.gstatic.com/firebasejs/13.0.0/firebase-app.js'),
    import('https://www.gstatic.com/firebasejs/13.0.0/firebase-auth.js'),
    import('https://www.gstatic.com/firebasejs/13.0.0/firebase-firestore.js')
  ]);
  sink=receiver;authSdk=identity;cloudSdk=cloud;
  const firebase=app.initializeApp(config);auth=identity.getAuth(firebase);db=cloud.getFirestore(firebase);
  auth.useDeviceLanguage();await identity.setPersistence(auth,identity.browserLocalPersistence);
  transport=createTaskTransport(db,cloud);
  stopAuth=identity.onAuthStateChanged(auth,user=>notify('AuthChanged',user?{uid:user.uid,displayName:user.displayName||user.email||user.phoneNumber||'Your account',isAnonymous:user.isAnonymous}:null));
}
const authCall=async operation=>{try{await operation();return null;}catch(error){return error.code||'auth/unknown';}};
export function signIn(provider) {
  const identity=provider==='apple'?new authSdk.OAuthProvider('apple.com'):new authSdk.GoogleAuthProvider();
  if(provider==='apple'){identity.addScope('email');identity.addScope('name');}
  return authCall(()=>authSdk.signInWithPopup(auth,identity));
}
export const signOut=()=>authCall(()=>authSdk.signOut(auth));
export function resetPhone(){confirmation=null;if(verifier){verifier.clear();verifier=null;}}
export function sendCode(phone){return authCall(async()=>{resetPhone();verifier=new authSdk.RecaptchaVerifier(auth,'recaptcha',{size:'normal'});confirmation=await authSdk.signInWithPhoneNumber(auth,phone,verifier);});}
export function verifyCode(code){return authCall(()=>confirmation.confirm(code));}
export function stop(){if(stopTasks){stopTasks();stopTasks=null;}}
const check=uid=>{if(!auth.currentUser||auth.currentUser.isAnonymous||auth.currentUser.uid!==uid)throw new Error('Session changed');};
export function watch(uid,epoch){stop();check(uid);stopTasks=transport.listen(uid,(items,metadata)=>notify('TasksChanged',{epoch,items,fromCache:metadata.fromCache,hasPendingWrites:metadata.hasPendingWrites}),error=>notify('TasksFailed',epoch,error.code));}
export function add(uid,item){check(uid);return transport.add(uid,item);}
export function toggle(uid,id,done,completedDay){check(uid);return transport.toggle(uid,id,done,completedDay);}
export function edit(uid,id,text,category,daily,dueDay,priority){check(uid);return transport.edit(uid,id,text,category,daily,dueDay,priority);}
export function remove(uid,id){check(uid);return transport.remove(uid,id);}
export function deleteBatch(uid,ids){check(uid);return transport.deleteBatch(uid,ids);}
export function importBatch(uid,items){check(uid);return transport.importBatch(uid,items);}
export function restore(uid,before,expected){check(uid);return transport.restore(uid,before,expected);}
export const getLocal=key=>localStorage.getItem(key);
export const setLocal=(key,value)=>localStorage.setItem(key,value);
export function dispose(){stop();resetPhone();stopAuth?.();sink=null;}
